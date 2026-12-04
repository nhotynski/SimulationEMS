using IndustrialConveyor.Simulation.Movement;
using UnityEngine;

namespace IndustrialConveyor.Simulation.Logic
{
    /// <summary>
    /// Frequency inverter function block of one trolley. It only turns a speed setpoint into an actual speed using its ramps.
    /// It knows nothing about the track, positions or the PLC interface.
    ///
    /// Inputs (set by the trolley logic):  <see cref="SetpointSpeedMetersPerSecond"/> (signed, negative = reverse),
    ///   <see cref="AccelerationMetersPerSecondSquared"/>, <see cref="DecelerationMetersPerSecondSquared"/>,
    ///   <see cref="MaximumSpeedMetersPerSecond"/>.
    /// Inputs (set by the track simulation, not by the trolley logic):  <see cref="ForwardSpeedLimitMetersPerSecond"/> and
    ///   <see cref="ReverseSpeedLimitMetersPerSecond"/> (the speed from which the trolley can still stop before a trolley or the end
    ///   of the track) and <see cref="ForceStop"/> (emergency stop or drive fault).
    /// Output: <see cref="ActualSpeedMetersPerSecond"/> (signed). The track simulation moves the trolley with it.
    /// </summary>
    public sealed class FrequencyInverter
    {
        /// <summary>Creates an inverter at standstill.</summary>
        public FrequencyInverter(float maximumSpeedMetersPerSecond, float accelerationMetersPerSecondSquared,
            float decelerationMetersPerSecondSquared)
        {
            MaximumSpeedMetersPerSecond = maximumSpeedMetersPerSecond;
            AccelerationMetersPerSecondSquared = accelerationMetersPerSecondSquared;
            DecelerationMetersPerSecondSquared = decelerationMetersPerSecondSquared;
        }

        /// <summary>Gets or sets the commanded speed in meters per second; negative drives backwards.</summary>
        public float SetpointSpeedMetersPerSecond { get; set; }

        /// <summary>Gets or sets the ramp used while speeding up in the current direction (m/s^2).</summary>
        public float AccelerationMetersPerSecondSquared { get; set; }

        /// <summary>Gets or sets the ramp used while slowing down, stopping and reversing through standstill (m/s^2).</summary>
        public float DecelerationMetersPerSecondSquared { get; set; }

        /// <summary>Gets or sets the highest speed in either direction (m/s).</summary>
        public float MaximumSpeedMetersPerSecond { get; set; }

        /// <summary>Gets or sets the highest forward speed the track allows right now (m/s). Infinity when unrestricted.</summary>
        public float ForwardSpeedLimitMetersPerSecond { get; set; } = float.PositiveInfinity;

        /// <summary>Gets or sets the highest reverse speed (magnitude) the track allows right now (m/s). Infinity when unrestricted.</summary>
        public float ReverseSpeedLimitMetersPerSecond { get; set; } = float.PositiveInfinity;

        /// <summary>Gets or sets whether the setpoint is forced to zero (emergency stop, drive fault).</summary>
        public bool ForceStop { get; set; }

        /// <summary>Gets the actual speed in meters per second; negative while reversing.</summary>
        public float ActualSpeedMetersPerSecond { get; internal set; }

        /// <summary>Calculates the speed after one step without applying it; the caller commits it to <see cref="ActualSpeedMetersPerSecond"/>.</summary>
        public float Calculate(float deltaTimeSeconds)
        {
            var setpoint = ForceStop
                ? 0f
                : Mathf.Clamp(SetpointSpeedMetersPerSecond, -ReverseSpeedLimitMetersPerSecond, ForwardSpeedLimitMetersPerSecond);
            return TrolleyDriveModel.AdvanceSignedSpeed(ActualSpeedMetersPerSecond, setpoint, MaximumSpeedMetersPerSecond,
                AccelerationMetersPerSecondSquared, DecelerationMetersPerSecondSquared, deltaTimeSeconds);
        }
    }
}
