using System.Collections.Generic;
using IndustrialConveyor.Simulation.Communication;
using IndustrialConveyor.Simulation.Logic;
using IndustrialConveyor.Simulation.Suspension;
using IndustrialConveyor.Simulation.Track;
using IndustrialConveyor.Simulation.TrolleyTypes;

namespace IndustrialConveyor.Simulation.Movement
{
    /// <summary>Summarizes the trolley's high-level simulated operation.</summary>
    public enum TrolleyOperatingState
    {
        Stopped,
        Moving,
        Braking,
        EmergencyStopping,
        Faulted
    }

    /// <summary>Summarizes the independent electric drive state.</summary>
    public enum TrolleyDriveState
    {
        Ready,
        Running,
        Stopped,
        EmergencyStopped,
        Faulted
    }

    /// <summary>Runtime-only simulation state for one trolley.</summary>
    public sealed class TrolleyData
    {
        internal const int MaximumTrailLength = 4;

        internal TrolleyData(string trolleyId, TrolleySuspension suspension, TrackEdge edge, float simulationPositionMeters,
            float targetSpeedMetersPerSecond)
        {
            TrolleyId = trolleyId;
            Suspension = suspension;
            TrolleyType = suspension.TrolleyType;
            Edge = edge;
            InitialEdge = edge;
            InitialPositionMeters = simulationPositionMeters;
            SimulationPositionMeters = simulationPositionMeters;
            Inverter = new FrequencyInverter(TrolleyType.MaximumSpeedMetersPerSecond, TrolleyType.AccelerationMetersPerSecondSquared,
                TrolleyType.DecelerationMetersPerSecondSquared);
            Logic = new TrolleyLogic(this);
            TargetSpeedMetersPerSecond = targetSpeedMetersPerSecond;
            DriveState = TrolleyDriveState.Ready;
            OperatingState = TrolleyOperatingState.Stopped;
        }

        /// <summary>Gets the unique runtime trolley identifier.</summary>
        public string TrolleyId { get; }

        /// <summary>Gets the data-driven trolley type.</summary>
        public TrolleyTypeDefinition TrolleyType { get; }

        /// <summary>Gets the track edge the trolley center is on (the only edge of a simple loop).</summary>
        public TrackEdge Edge { get; internal set; }

        /// <summary>Gets the internal mathematical position of the trolley center in meters along <see cref="Edge"/>.</summary>
        public float SimulationPositionMeters { get; internal set; }

        /// <summary>Gets the actual simulated speed in meters per second; negative while the trolley reverses.</summary>
        public float ActualSpeedMetersPerSecond
        {
            get => Inverter.ActualSpeedMetersPerSecond;
            internal set => Inverter.ActualSpeedMetersPerSecond = value;
        }

        /// <summary>Gets the commanded speed in meters per second; negative commands reverse travel.</summary>
        public float TargetSpeedMetersPerSecond
        {
            get => Inverter.SetpointSpeedMetersPerSecond;
            internal set => Inverter.SetpointSpeedMetersPerSecond = value;
        }

        /// <summary>Gets the frequency inverter of the trolley; it holds the speed setpoint, the ramps and the actual speed.</summary>
        public FrequencyInverter Inverter { get; }

        /// <summary>Gets the trolley logic that drives the inverter from the PLC interface.</summary>
        public TrolleyLogic Logic { get; }

        /// <summary>Gets the configured acceleration in meters per second squared.</summary>
        public float AccelerationMetersPerSecondSquared => TrolleyType.AccelerationMetersPerSecondSquared;

        /// <summary>Gets the configured deceleration in meters per second squared.</summary>
        public float DecelerationMetersPerSecondSquared => TrolleyType.DecelerationMetersPerSecondSquared;

        /// <summary>Gets the current operating state.</summary>
        public TrolleyOperatingState OperatingState { get; internal set; }

        /// <summary>Gets the independent drive state.</summary>
        public TrolleyDriveState DriveState { get; internal set; }

        /// <summary>Gets an optional drive or simulation error.</summary>
        public string ErrorState { get; internal set; }

        /// <summary>Gets the PLC interface process images of this trolley (display only, not used by the simulation yet).</summary>
        public TrolleyInterfaceData Interface { get; } = new TrolleyInterfaceData();

        /// <summary>Gets the lowering platform of a lifting trolley; null for an ordinary trolley.</summary>
        public TrolleyLift Lift { get; internal set; }

        internal TrolleySuspension Suspension { get; }

        internal int StepIndex { get; set; }
        internal TrackEdge InitialEdge { get; set; }
        internal float InitialPositionMeters { get; set; }
        internal bool IsEmergencyStopped { get; set; }
        internal bool IsDriveFaulted { get; set; }

        /// <summary>Gets whether the trolley stands on a lift platform that is carrying it to another level.</summary>
        internal bool IsCarried { get; set; }

        /// <summary>Gets the height of the trolley above its track edge while a lift carries it, in meters.</summary>
        public float VerticalOffsetMeters
        {
            get => verticalOffsetMeters;
            internal set
            {
                verticalOffsetMeters = value;
                Suspension.VerticalOffsetMeters = value;
            }
        }

        private float verticalOffsetMeters;

        /// <summary>Gets the edges travelled before <see cref="Edge"/>, most recent first, used to place the rear wheel.</summary>
        internal List<TrackEdge> Trail { get; } = new List<TrackEdge>();

        internal void EnterEdge(TrackEdge edge)
        {
            Trail.Insert(0, Edge);
            if (Trail.Count > MaximumTrailLength)
                Trail.RemoveAt(Trail.Count - 1);
            Edge = edge;
        }

        internal void Place(TrackEdge edge, float meters)
        {
            Edge = edge;
            SimulationPositionMeters = meters;
            Trail.Clear();
            IsCarried = false;
            VerticalOffsetMeters = 0f;
        }
    }
}
