using System;
using System.Globalization;

namespace IndustrialConveyor.Simulation.Communication
{
    /// <summary>Describes the PLC data type of one interface tag.</summary>
    public enum InterfaceTagType
    {
        Bool,
        Byte,
        Word,
        Int,
        DInt,
        Real,
        Bytes
    }

    /// <summary>Describes one tag of the PLC interface process image and decodes its value (Siemens big-endian).</summary>
    public sealed class InterfaceTag
    {
        internal InterfaceTag(string name, InterfaceTagType type, int byteOffset, int bitIndex, int length)
        {
            Name = name;
            Type = type;
            ByteOffset = byteOffset;
            BitIndex = bitIndex;
            SizeBytes = GetSize(type, length);
        }

        /// <summary>Gets the tag name.</summary>
        public string Name { get; }

        /// <summary>Gets the PLC data type.</summary>
        public InterfaceTagType Type { get; }

        /// <summary>Gets the byte offset inside the 80 byte process image.</summary>
        public int ByteOffset { get; }

        /// <summary>Gets the bit number for <see cref="InterfaceTagType.Bool"/> tags.</summary>
        public int BitIndex { get; }

        /// <summary>Gets the size of the tag in bytes (1 for a bit).</summary>
        public int SizeBytes { get; }

        /// <summary>Gets whether the tag is an unused reserve.</summary>
        public bool IsSpare => Name.StartsWith("Spare", StringComparison.Ordinal);

        /// <summary>Gets the PLC data type name as used in the tag table.</summary>
        public string TypeName => Type == InterfaceTagType.Bytes ? $"Byte[{SizeBytes}]" : Type.ToString();

        /// <summary>Gets the PLC address, for example %ID4, %IW40 or %Q46.1, for the given area letter (I or Q).</summary>
        public string GetAddress(char area)
        {
            switch (Type)
            {
                case InterfaceTagType.Bool:
                    return $"%{area}{ByteOffset}.{BitIndex}";
                case InterfaceTagType.Byte:
                    return $"%{area}B{ByteOffset}";
                case InterfaceTagType.Word:
                case InterfaceTagType.Int:
                    return $"%{area}W{ByteOffset}";
                case InterfaceTagType.DInt:
                case InterfaceTagType.Real:
                    return $"%{area}D{ByteOffset}";
                default:
                    return $"%{area}B{ByteOffset}..{ByteOffset + SizeBytes - 1}";
            }
        }

        /// <summary>Reads the value of a <see cref="InterfaceTagType.Bool"/> tag.</summary>
        public bool ReadBool(byte[] image)
        {
            return (image[ByteOffset] & (1 << BitIndex)) != 0;
        }

        /// <summary>Reads a Byte, Word, Int or DInt tag.</summary>
        public long ReadInteger(byte[] image)
        {
            switch (Type)
            {
                case InterfaceTagType.Byte:
                    return image[ByteOffset];
                case InterfaceTagType.Word:
                    return (ushort)((image[ByteOffset] << 8) | image[ByteOffset + 1]);
                case InterfaceTagType.Int:
                    return (short)((image[ByteOffset] << 8) | image[ByteOffset + 1]);
                case InterfaceTagType.DInt:
                    return ReadInt32(image);
                default:
                    throw new InvalidOperationException($"Tag {Name} is not an integer tag.");
            }
        }

        /// <summary>Reads a <see cref="InterfaceTagType.Real"/> tag.</summary>
        public float ReadReal(byte[] image)
        {
            return BitConverter.Int32BitsToSingle(ReadInt32(image));
        }

        /// <summary>Writes a <see cref="InterfaceTagType.Real"/> tag.</summary>
        public void WriteReal(byte[] image, float value)
        {
            if (Type != InterfaceTagType.Real)
                throw new InvalidOperationException($"Tag {Name} is not a Real tag.");
            WriteInt32(image, BitConverter.SingleToInt32Bits(value));
        }

        /// <summary>Writes a DInt tag.</summary>
        public void WriteDInt(byte[] image, int value)
        {
            if (Type != InterfaceTagType.DInt)
                throw new InvalidOperationException($"Tag {Name} is not a DInt tag.");
            WriteInt32(image, value);
        }

        /// <summary>Writes a Bool tag.</summary>
        public void WriteBool(byte[] image, bool value)
        {
            if (Type != InterfaceTagType.Bool)
                throw new InvalidOperationException($"Tag {Name} is not a Bool tag.");
            if (value)
                image[ByteOffset] |= (byte)(1 << BitIndex);
            else
                image[ByteOffset] &= (byte)~(1 << BitIndex);
        }

        /// <summary>Writes a Byte, Word, Int or DInt tag; returns false (and writes nothing) when the value does not fit the type.</summary>
        public bool TryWriteInteger(byte[] image, long value)
        {
            switch (Type)
            {
                case InterfaceTagType.Byte:
                    if (value < byte.MinValue || value > byte.MaxValue)
                        return false;
                    image[ByteOffset] = (byte)value;
                    return true;
                case InterfaceTagType.Word:
                    if (value < ushort.MinValue || value > ushort.MaxValue)
                        return false;
                    WriteInt16(image, (int)value);
                    return true;
                case InterfaceTagType.Int:
                    if (value < short.MinValue || value > short.MaxValue)
                        return false;
                    WriteInt16(image, (int)value);
                    return true;
                case InterfaceTagType.DInt:
                    if (value < int.MinValue || value > int.MaxValue)
                        return false;
                    WriteInt32(image, (int)value);
                    return true;
                default:
                    throw new InvalidOperationException($"Tag {Name} is not an integer tag.");
            }
        }

        /// <summary>
        /// Parses text typed by the user and writes it to the image; returns false when the text is not a valid value for the tag.
        /// </summary>
        public bool TryWriteText(byte[] image, string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return false;
            text = text.Trim().Replace(',', '.');
            switch (Type)
            {
                case InterfaceTagType.Bool:
                    if (text != "0" && text != "1")
                        return false;
                    WriteBool(image, text == "1");
                    return true;
                case InterfaceTagType.Real:
                    if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var real) ||
                        float.IsNaN(real) || float.IsInfinity(real))
                        return false;
                    WriteReal(image, real);
                    return true;
                case InterfaceTagType.Bytes:
                    return false;
                default:
                    return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer) &&
                           TryWriteInteger(image, integer);
            }
        }

        /// <summary>Formats the current value of the tag for display.</summary>
        public string FormatValue(byte[] image)
        {
            switch (Type)
            {
                case InterfaceTagType.Bool:
                    return ReadBool(image) ? "1" : "0";
                case InterfaceTagType.Real:
                    return ReadReal(image).ToString("0.###", CultureInfo.InvariantCulture);
                case InterfaceTagType.Bytes:
                    return BitConverter.ToString(image, ByteOffset, SizeBytes).Replace('-', ' ');
                default:
                    return ReadInteger(image).ToString(CultureInfo.InvariantCulture);
            }
        }

        private void WriteInt16(byte[] image, int value)
        {
            image[ByteOffset] = (byte)(value >> 8);
            image[ByteOffset + 1] = (byte)value;
        }

        private void WriteInt32(byte[] image, int value)
        {
            image[ByteOffset] = (byte)(value >> 24);
            image[ByteOffset + 1] = (byte)(value >> 16);
            image[ByteOffset + 2] = (byte)(value >> 8);
            image[ByteOffset + 3] = (byte)value;
        }

        private int ReadInt32(byte[] image)
        {
            return (image[ByteOffset] << 24) | (image[ByteOffset + 1] << 16) | (image[ByteOffset + 2] << 8) |
                   image[ByteOffset + 3];
        }

        private static int GetSize(InterfaceTagType type, int length)
        {
            switch (type)
            {
                case InterfaceTagType.Bool:
                case InterfaceTagType.Byte:
                    return 1;
                case InterfaceTagType.Word:
                case InterfaceTagType.Int:
                    return 2;
                case InterfaceTagType.DInt:
                case InterfaceTagType.Real:
                    return 4;
                default:
                    return length;
            }
        }
    }
}
