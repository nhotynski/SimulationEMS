using System.Collections.Generic;

namespace IndustrialConveyor.Simulation.Communication
{
    /// <summary>Describes one direction of the PLC interface: a named block of tags in an 80 byte process image.</summary>
    public sealed class InterfaceBlock
    {
        internal InterfaceBlock(string title, string udtName, char area, IReadOnlyList<InterfaceTag> tags)
        {
            Title = title;
            UdtName = udtName;
            Area = area;
            Tags = tags;
        }

        /// <summary>Gets the direction title, for example EMS1>Master.</summary>
        public string Title { get; }

        /// <summary>Gets the PLC UDT name.</summary>
        public string UdtName { get; }

        /// <summary>Gets the address area letter: I for inputs, Q for outputs.</summary>
        public char Area { get; }

        /// <summary>Gets the tags in address order.</summary>
        public IReadOnlyList<InterfaceTag> Tags { get; }
    }

    /// <summary>The PLC interface tag layout shared by every trolley (source: Dla_glupka_interfejs.xlsx, sheet PLC Tags).</summary>
    public static class TrolleyInterfaceLayout
    {
        /// <summary>Gets the size of each process image in bytes.</summary>
        public const int ImageSizeBytes = 80;

        /// <summary>Gets the EMS to master block (inputs, %I).</summary>
        public static InterfaceBlock EmsToMaster { get; } = new InterfaceBlock(
            "EMS1>Master", "UDT_small_ems>master", 'I', new[]
            {
                Tag("R1002_ActValSpeed", InterfaceTagType.Real, 0),
                Tag("I1004_ActPos", InterfaceTagType.DInt, 4),
                Tag("I1752_PosOffset", InterfaceTagType.DInt, 8),
                Tag("I2487_HBS", InterfaceTagType.DInt, 12),
                Tag("I1070_ActFltCode", InterfaceTagType.DInt, 16),
                Tag("I1182_BrakeTest1", InterfaceTagType.DInt, 20),
                Tag("I1183_BrakeTest2", InterfaceTagType.DInt, 24),
                Tag("I9999_Sensors", InterfaceTagType.DInt, 28),
                Tag("I9999_ES", InterfaceTagType.DInt, 32),
                Tag("Spare", InterfaceTagType.DInt, 36),
                Tag("I1179_DataPacksInTotal", InterfaceTagType.Int, 40),
                Tag("I1180_DataPackNo", InterfaceTagType.Int, 42),
                Tag("Spare_1", InterfaceTagType.Byte, 44),
                Tag("Spare_3", InterfaceTagType.Byte, 45),
                Tag("Cabinet_S1268_CFV", InterfaceTagType.Bool, 46, 0),
                Tag("Cabinet_S1269_CWV", InterfaceTagType.Bool, 46, 1),
                Tag("Cabinet_S1251_Auto", InterfaceTagType.Bool, 46, 2),
                Tag("Cabinet_S1257_Manu", InterfaceTagType.Bool, 46, 3),
                Tag("Cabinet_S1526_SetModeAct", InterfaceTagType.Bool, 46, 4),
                Tag("Cabinet_S1767_LocalOperate", InterfaceTagType.Bool, 46, 5),
                Tag("Travel_S1268_CFV", InterfaceTagType.Bool, 46, 6),
                Tag("Travel_S1269_CWV", InterfaceTagType.Bool, 46, 7),
                Tag("Travel_S1251_Auto", InterfaceTagType.Bool, 47, 0),
                Tag("Travel_S1257_Manu", InterfaceTagType.Bool, 47, 1),
                Tag("Travel_S1526_SetModeAct", InterfaceTagType.Bool, 47, 2),
                Tag("Travel_S1767_LocalOperate", InterfaceTagType.Bool, 47, 3),
                Tag("Cleaner_S1268_CFV", InterfaceTagType.Bool, 47, 4),
                Tag("Cleaner_S1269_CWV", InterfaceTagType.Bool, 47, 5),
                Tag("Cleaner_S1251_Auto", InterfaceTagType.Bool, 47, 6),
                Tag("Cleaner_S1257_Manu", InterfaceTagType.Bool, 47, 7),
                Tag("Cleaner_S1526_SetModeAct", InterfaceTagType.Bool, 48, 0),
                Tag("Cleaner_S1767_LocalOperate", InterfaceTagType.Bool, 48, 1),
                Tag("Global_S1268_CFV", InterfaceTagType.Bool, 48, 2),
                Tag("Global_S1269_CWV", InterfaceTagType.Bool, 48, 3),
                Tag("S1027_Pos", InterfaceTagType.Bool, 48, 4),
                Tag("S1120_Run", InterfaceTagType.Bool, 48, 5),
                Tag("S2251_On", InterfaceTagType.Bool, 48, 6),
                Tag("S1114_Stop", InterfaceTagType.Bool, 48, 7),
                Tag("S1182_BrakeTestOK", InterfaceTagType.Bool, 49, 0),
                Tag("S1177_DataReceived", InterfaceTagType.Bool, 49, 1),
                Tag("Spare_2", InterfaceTagType.Bool, 49, 2),
                Tag("Spare_4", InterfaceTagType.Bool, 49, 3),
                Tag("Spare_5", InterfaceTagType.Bool, 49, 4),
                Tag("Spare_6", InterfaceTagType.Bool, 49, 5),
                Tag("Spare_7", InterfaceTagType.Bool, 49, 6),
                Tag("Spare_8", InterfaceTagType.Bool, 49, 7),
                Tag("DataFrameArray", InterfaceTagType.Bytes, 50, 0, 30),
            });

        /// <summary>Gets the master to EMS block (outputs, %Q).</summary>
        public static InterfaceBlock MasterToEms { get; } = new InterfaceBlock(
            "Master>EMS1", "UDT_small_master>ems", 'Q', new[]
            {
                Tag("R1201_MaxSpeed", InterfaceTagType.Real, 0),
                Tag("R1200_MinSpeed", InterfaceTagType.Real, 4),
                Tag("I1023_DestPos", InterfaceTagType.DInt, 8),
                Tag("I1013_SetRamp", InterfaceTagType.DInt, 12),
                Tag("I1257_LimSwSWFwd", InterfaceTagType.DInt, 16),
                Tag("I1258_LimSwSWRev", InterfaceTagType.DInt, 20),
                Tag("I1204_SlApprDist", InterfaceTagType.DInt, 24),
                Tag("I2487_HBS", InterfaceTagType.DInt, 28),
                Tag("I1179_DataPacksInTotal", InterfaceTagType.Int, 32),
                Tag("I1180_DataPackNo", InterfaceTagType.Int, 34),
                Tag("I1186_AutoMP", InterfaceTagType.Int, 36),
                Tag("I1187_ManuMP", InterfaceTagType.Int, 38),
                Tag("I1181_FGNo", InterfaceTagType.Int, 40),
                Tag("Spare", InterfaceTagType.Word, 42),
                Tag("Spare_1", InterfaceTagType.Word, 44),
                Tag("C1259_Auto", InterfaceTagType.Bool, 46, 0),
                Tag("C1258_Manu", InterfaceTagType.Bool, 46, 1),
                Tag("C1269_SetModeAct", InterfaceTagType.Bool, 46, 2),
                Tag("C1251_Ackn", InterfaceTagType.Bool, 46, 3),
                Tag("C1264_Mute", InterfaceTagType.Bool, 46, 4),
                Tag("C1270_ManuFast", InterfaceTagType.Bool, 46, 5),
                Tag("C1271_LampTest", InterfaceTagType.Bool, 46, 6),
                Tag("S1172_CCTransPos", InterfaceTagType.Bool, 46, 7),
                Tag("S1154_NoOp", InterfaceTagType.Bool, 47, 0),
                Tag("C1088_StaOp", InterfaceTagType.Bool, 47, 1),
                Tag("C1089_StoOp", InterfaceTagType.Bool, 47, 2),
                Tag("S1150_EnOp", InterfaceTagType.Bool, 47, 3),
                Tag("S1173_EnblFwdUp", InterfaceTagType.Bool, 47, 4),
                Tag("S1174_EnblRevDown", InterfaceTagType.Bool, 47, 5),
                Tag("S1290_MDriveOn", InterfaceTagType.Bool, 47, 6),
                Tag("S1252_Enbl", InterfaceTagType.Bool, 47, 7),
                Tag("S1177_DataReceived", InterfaceTagType.Bool, 48, 0),
                Tag("C1086_BrakeTestStart", InterfaceTagType.Bool, 48, 1),
                Tag("S1178_EMSOcc", InterfaceTagType.Bool, 48, 2),
                Tag("S1179_ServiceFlag", InterfaceTagType.Bool, 48, 3),
                Tag("S1180_SpecialFlag", InterfaceTagType.Bool, 48, 4),
                Tag("S1181_Deactivated", InterfaceTagType.Bool, 48, 5),
                Tag("S1183_AutoMP", InterfaceTagType.Bool, 48, 6),
                Tag("S1184_ManuMP", InterfaceTagType.Bool, 48, 7),
                Tag("Spare_2", InterfaceTagType.Bool, 49, 0),
                Tag("Spare_3", InterfaceTagType.Bool, 49, 1),
                Tag("Spare_4", InterfaceTagType.Bool, 49, 2),
                Tag("Spare_5", InterfaceTagType.Bool, 49, 3),
                Tag("Spare_6", InterfaceTagType.Bool, 49, 4),
                Tag("Spare_7", InterfaceTagType.Bool, 49, 5),
                Tag("Spare_8", InterfaceTagType.Bool, 49, 6),
                Tag("Spare_9", InterfaceTagType.Bool, 49, 7),
                Tag("DataFrameArray", InterfaceTagType.Bytes, 50, 0, 30),
            });

        /// <summary>Finds a tag of the block by name.</summary>
        public static InterfaceTag FindTag(InterfaceBlock block, string name)
        {
            foreach (var tag in block.Tags)
            {
                if (tag.Name == name)
                    return tag;
            }
            throw new System.ArgumentException($"Tag {name} not found in {block.Title}.", nameof(name));
        }

        private static InterfaceTag Tag(string name, InterfaceTagType type, int byteOffset, int bitIndex = 0, int length = 0)
        {
            return new InterfaceTag(name, type, byteOffset, bitIndex, length);
        }
    }
}
