using System.Globalization;
using IndustrialConveyor.Simulation.Communication;
using IndustrialConveyor.Simulation.Track;
using UnityEngine;

namespace IndustrialConveyor.Simulation.Movement
{
    /// <summary>
    /// Drives a trolley from the master to EMS interface image. It travels to the barcode in I1023_DestPos at the fast speed
    /// R1201_MaxSpeed, brakes down to the slow speed R1200_MinSpeed within I1013_SetRamp milliseconds so that it is slow when it is
    /// I1204_SlApprDist before the target, drives slow from there and stops on the target. I1013_SetRamp also sets the acceleration:
    /// it takes that many milliseconds to accelerate from standstill to the fast speed. It does not move when the destination is
    /// above I1257_LimSwSWFwd or below I1258_LimSwSWRev. It drives backwards when the target is closer behind the trolley than ahead.
    /// Speeds are in mm/s, distances and positions are barcode values in mm.
    /// Only trolleys with <see cref="TrolleyInterfaceData.ControlEnabled"/> are affected.
    /// </summary>
    public static class TrolleyInterfaceController
    {
        /// <summary>Gets the distance from the target at which a trolley counts as arrived, in meters.</summary>
        public const float ArrivalToleranceMeters = 0.01f;

        // Plan the final stop with a little less than the real deceleration so the drive's one-step lag does not overshoot.
        private const float BrakingFactor = 0.9f;

        private static readonly InterfaceBlock Block = TrolleyInterfaceLayout.MasterToEms;
        private static readonly InterfaceTag FastSpeed = TrolleyInterfaceLayout.FindTag(Block, "R1201_MaxSpeed");
        private static readonly InterfaceTag SlowSpeed = TrolleyInterfaceLayout.FindTag(Block, "R1200_MinSpeed");
        private static readonly InterfaceTag DestinationPosition = TrolleyInterfaceLayout.FindTag(Block, "I1023_DestPos");
        private static readonly InterfaceTag Ramp = TrolleyInterfaceLayout.FindTag(Block, "I1013_SetRamp");
        private static readonly InterfaceTag ForwardLimit = TrolleyInterfaceLayout.FindTag(Block, "I1257_LimSwSWFwd");
        private static readonly InterfaceTag ReverseLimit = TrolleyInterfaceLayout.FindTag(Block, "I1258_LimSwSWRev");
        private static readonly InterfaceTag SlowApproachDistance = TrolleyInterfaceLayout.FindTag(Block, "I1204_SlApprDist");

        /// <summary>
        /// Calculates the speed to command for the remaining distance. The trolley brakes from the fast speed with a constant
        /// deceleration (fast - slow) / ramp so that it reaches the slow speed at the slow approach distance, then drives slow and
        /// stops on the target with the drive's own deceleration. Without a slow speed it brakes straight to a stop on the target.
        /// <paramref name="rampDecelerationMetersPerSecondSquared"/> is the deceleration the drive must be able to apply while braking
        /// down from the fast speed, or 0 outside that phase.
        /// </summary>
        public static float CalculateTargetSpeed(float distanceMeters, float fastMetersPerSecond, float slowMetersPerSecond,
            float slowApproachDistanceMeters, float rampSeconds, float driveDecelerationMetersPerSecondSquared,
            float driveMaximumMetersPerSecond, out float rampDecelerationMetersPerSecondSquared)
        {
            rampDecelerationMetersPerSecondSquared = 0f;
            var fast = Mathf.Clamp(fastMetersPerSecond, 0f, driveMaximumMetersPerSecond);
            if (fast <= 0f || distanceMeters <= ArrivalToleranceMeters)
                return 0f;

            var slow = Mathf.Clamp(slowMetersPerSecond, 0f, fast);
            var stopDeceleration = driveDecelerationMetersPerSecondSquared * BrakingFactor;
            var ramp = rampSeconds > 0f && fast > slow ? (fast - slow) / rampSeconds : stopDeceleration;

            if (slow <= 0f)
            {
                var straightToStop = Mathf.Sqrt(2f * ramp * distanceMeters);
                if (straightToStop < fast)
                    rampDecelerationMetersPerSecondSquared = ramp;
                return Mathf.Min(fast, straightToStop);
            }

            var stopDistance = slow * slow / (2f * stopDeceleration);
            if (distanceMeters <= stopDistance)
                return 0f;

            var slowStart = Mathf.Max(Mathf.Max(0f, slowApproachDistanceMeters), stopDistance);
            if (distanceMeters <= slowStart)
                return slow;

            var envelope = Mathf.Sqrt(slow * slow + 2f * ramp * (distanceMeters - slowStart));
            if (envelope < fast)
                rampDecelerationMetersPerSecondSquared = ramp;
            return Mathf.Min(fast, envelope);
        }

        internal static void Apply(TrolleyData trolley, TrackNetwork network)
        {
            var data = trolley.Interface;
            if (!data.ControlEnabled)
            {
                data.ControlStatus = "OFF";
                trolley.BrakingBoostMetersPerSecondSquared = 0f;
                trolley.AccelerationOverrideMetersPerSecondSquared = 0f;
                return;
            }

            var image = data.MasterToEms;
            var fast = FastSpeed.ReadReal(image) * 0.001f;
            var slow = SlowSpeed.ReadReal(image) * 0.001f;
            var destination = (int)DestinationPosition.ReadInteger(image);
            var rampSeconds = Ramp.ReadInteger(image) * 0.001f;

            var target = 0f;
            var boost = 0f;
            if (float.IsNaN(fast) || float.IsNaN(slow) || float.IsInfinity(fast) || float.IsInfinity(slow))
            {
                data.ControlStatus = "HOLD: invalid speed";
            }
            else if (ForwardLimit.ReadInteger(image) < destination)
            {
                data.ControlStatus = "HOLD: LimSwSWFwd < DestPos";
            }
            else if (ReverseLimit.ReadInteger(image) > destination)
            {
                data.ControlStatus = "HOLD: LimSwSWRev > DestPos";
            }
            else if (fast <= 0f)
            {
                data.ControlStatus = "HOLD: MaxSpeed = 0";
            }
            else if (!TryResolveDestination(trolley, network, destination, out var center))
            {
                data.ControlStatus = $"NO TARGET: barcode {destination.ToString(CultureInfo.InvariantCulture)} not on track";
            }
            else if (!TryGetRouteDistance(trolley, network, center, out var distance, out var reverse))
            {
                data.ControlStatus = "NO ROUTE: target not on the route ahead or behind";
            }
            else
            {
                var speed = CalculateTargetSpeed(distance, fast, slow, SlowApproachDistance.ReadInteger(image) * 0.001f,
                    rampSeconds, trolley.DecelerationMetersPerSecondSquared,
                    trolley.TrolleyType.MaximumSpeedMetersPerSecond, out boost);
                target = reverse ? -speed : speed;
                data.ControlStatus = distance <= ArrivalToleranceMeters
                    ? "ARRIVED"
                    : $"MOVING {(reverse ? "REVERSE " : string.Empty)}({DescribePhase(speed, fast, slow)}): " +
                      $"{distance.ToString("F2", CultureInfo.InvariantCulture)} m to go";
            }

            trolley.TargetSpeedMetersPerSecond = target;
            trolley.BrakingBoostMetersPerSecondSquared = boost;
            trolley.AccelerationOverrideMetersPerSecondSquared = rampSeconds > 0f && fast > 0f
                ? Mathf.Min(fast, trolley.TrolleyType.MaximumSpeedMetersPerSecond) / rampSeconds
                : 0f;
        }

        /// <summary>
        /// Finds the distance to the target by the shorter way: forward along the active route, or backwards along the
        /// way the trolley came. A tie goes forward.
        /// </summary>
        private static bool TryGetRouteDistance(TrolleyData trolley, TrackNetwork network, TrackLocation center, out float distance,
            out bool reverse)
        {
            var limit = network.TotalLengthMeters + 1f;
            var ahead = network.TryGetDistanceAhead(trolley.Edge, trolley.SimulationPositionMeters, center, limit,
                ArrivalToleranceMeters, out var forwardDistance);
            var behind = network.TryGetDistanceBehind(trolley.Edge, trolley.SimulationPositionMeters, trolley.Trail, center, limit,
                ArrivalToleranceMeters, out var backwardDistance);

            reverse = behind && (!ahead || backwardDistance < forwardDistance);
            distance = reverse ? backwardDistance : forwardDistance;
            return ahead || behind;
        }

        private static string DescribePhase(float target, float fast, float slow)
        {
            const float epsilon = 1e-3f;
            if (target >= fast - epsilon)
                return "fast";
            if (target <= slow + epsilon)
                return slow > 0f ? "slow" : "stopping";
            return "braking";
        }

        // The barcode lookup is cached per trolley; it only changes with the destination value or the track.
        private static bool TryResolveDestination(TrolleyData trolley, TrackNetwork network, int destination, out TrackLocation center)
        {
            var data = trolley.Interface;
            if (data.CachedNetwork != network || data.CachedDestination != destination)
            {
                data.CachedNetwork = network;
                data.CachedDestination = destination;
                data.CachedDestinationValid = false;
                if (destination >= 0 && network.TryFindBarcode(destination.ToString(CultureInfo.InvariantCulture), out var reader, out _))
                {
                    data.CachedCenter = network.ResolveOffset(reader.Edge, reader.Meters,
                        -trolley.TrolleyType.BarcodeReaderMountingPositionMeters.z, null);
                    data.CachedDestinationValid = true;
                }
            }

            center = data.CachedCenter;
            return data.CachedDestinationValid;
        }
    }
}
