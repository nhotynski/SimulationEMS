using IndustrialConveyor.Simulation.Track;

namespace IndustrialConveyor.Simulation.Communication
{
    /// <summary>Holds the PLC interface process images of one trolley.</summary>
    public sealed class TrolleyInterfaceData
    {
        /// <summary>Gets the image sent from the EMS to the master (inputs, %I0.0 - %IB79).</summary>
        public byte[] EmsToMaster { get; } = new byte[TrolleyInterfaceLayout.ImageSizeBytes];

        /// <summary>Gets the image sent from the master to the EMS (outputs, %Q0.0 - %QB79).</summary>
        public byte[] MasterToEms { get; } = new byte[TrolleyInterfaceLayout.ImageSizeBytes];

        /// <summary>Gets or sets whether the trolley drives according to <see cref="MasterToEms"/>. Off by default.</summary>
        public bool ControlEnabled { get; set; }

        /// <summary>Gets a short description of what the interface control is currently doing (shown in the window).</summary>
        public string ControlStatus { get; internal set; } = "OFF";

        internal int CachedDestination { get; set; } = int.MinValue;
        internal TrackNetwork CachedNetwork { get; set; }
        internal bool CachedDestinationValid { get; set; }
        internal TrackLocation CachedCenter { get; set; }
    }
}
