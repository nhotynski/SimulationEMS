using System.Globalization;
using IndustrialConveyor.Simulation.Communication;
using IndustrialConveyor.Simulation.Movement;
using IndustrialConveyor.Simulation.Track;
using UnityEngine;

namespace IndustrialConveyor.Simulation.Logic
{
    /// <summary>
    /// Trolley logic: the program that sits above the <see cref="FrequencyInverter"/> of one trolley. It reads the master to EMS
    /// interface image and the trolley's position and gives the inverter its setpoint and ramps. This is the place to change how a
    /// trolley behaves; the track simulation only moves it with the inverter's speed.
    ///
    /// The setpoint is only ever the fast speed (R1201_MaxSpeed), the slow speed (R1200_MinSpeed) or zero, never a value in
    /// between: the fast speed while the target (I1023_DestPos, a barcode in mm) is farther away than I1204_SlApprDist, the slow
    /// speed from that distance on, and zero on the target. I1013_SetRamp is the only ramp, as on a SEW MOVIFIT inverter: it is the
    /// time in milliseconds to change the speed by the reference speed (the trolley type's maximum speed, 1500 mm/s), so a smaller
    /// change takes proportionally less time, in every direction of change. The logic does not plan braking, so with a ramp that
    /// is too long the trolley passes the target and stops beyond it. Without a ramp (0) the trolley type's own acceleration and
    /// deceleration are used. The trolley drives backwards when the target is closer behind it
    /// than ahead; that direction is chosen when a new target is set. It does not move when the target is above I1257_LimSwSWFwd
    /// or below I1258_LimSwSWRev. Speeds are in mm/s, distances and positions are barcode values in mm. Only trolleys with
    /// <see cref="TrolleyInterfaceData.ControlEnabled"/> are driven by this logic; otherwise the setpoint is left to the manual
    /// target speed.
    ///
    /// The target counts as reached when the trolley is within the in-position window (an internal setting common to all trolleys, 
    /// <see cref="TrolleyInternalSettings"/>), and the setpoint is zero from then on.
    ///
    /// After arriving at the target, or passing it, the trolley stands until the target value is changed or the logic is switched
    /// off and on again; it never turns back by itself.
    /// </summary>
    public sealed class TrolleyLogic
    {
        // The distance to the target only shrinks while the trolley drives towards it; growing means it has passed the target.
        private const float PassedMarginMeters = 0.05f;

        private static readonly InterfaceBlock Block = TrolleyInterfaceLayout.MasterToEms;
        private static readonly InterfaceTag FastSpeed = TrolleyInterfaceLayout.FindTag(Block, "R1201_MaxSpeed");
        private static readonly InterfaceTag SlowSpeed = TrolleyInterfaceLayout.FindTag(Block, "R1200_MinSpeed");
        private static readonly InterfaceTag DestinationPosition = TrolleyInterfaceLayout.FindTag(Block, "I1023_DestPos");
        private static readonly InterfaceTag Ramp = TrolleyInterfaceLayout.FindTag(Block, "I1013_SetRamp");
        private static readonly InterfaceTag ForwardLimit = TrolleyInterfaceLayout.FindTag(Block, "I1257_LimSwSWFwd");
        private static readonly InterfaceTag ReverseLimit = TrolleyInterfaceLayout.FindTag(Block, "I1258_LimSwSWRev");
        private static readonly InterfaceTag SlowApproachDistance = TrolleyInterfaceLayout.FindTag(Block, "I1204_SlApprDist");

        private static readonly TrolleyInternalSettings DefaultSettings = new TrolleyInternalSettings();

        private readonly TrolleyData trolley;

        // The barcode lookup is cached; it only changes with the destination value or the track.
        private int cachedDestination = int.MinValue;
        private TrackNetwork cachedNetwork;
        private bool cachedDestinationValid;
        private TrackLocation cachedCenter;

        // The current move to a target.
        private bool hasMove;
        private int moveDestination;
        private bool moveReverse;
        private float lastDistance;
        private bool moveArrived;
        private bool movePassed;

        internal TrolleyLogic(TrolleyData trolley)
        {
            this.trolley = trolley;
        }

        /// <summary>
        /// Runs one cycle of the logic: reads the interface image and sets the inverter's setpoint and ramps. The internal settings
        /// are common to all trolleys; the defaults are used when none are given.
        /// </summary>
        public void Execute(TrackNetwork network, TrolleyInternalSettings settings = null)
        {
            var okWindowMeters = (settings ?? DefaultSettings).OkWindowMeters;
            var data = trolley.Interface;
            var inverter = trolley.Inverter;
            if (!data.ControlEnabled)
            {
                data.ControlStatus = "OFF";
                hasMove = false;
                inverter.AccelerationMetersPerSecondSquared = trolley.AccelerationMetersPerSecondSquared;
                inverter.DecelerationMetersPerSecondSquared = trolley.DecelerationMetersPerSecondSquared;
                return;
            }

            var image = data.MasterToEms;
            var maximum = trolley.TrolleyType.MaximumSpeedMetersPerSecond;
            var fast = Mathf.Clamp(FastSpeed.ReadReal(image) * 0.001f, 0f, maximum);
            var slow = Mathf.Clamp(SlowSpeed.ReadReal(image) * 0.001f, 0f, maximum);
            var destination = (int)DestinationPosition.ReadInteger(image);

            var setpoint = 0f;
            if (float.IsNaN(FastSpeed.ReadReal(image)) || float.IsNaN(SlowSpeed.ReadReal(image)))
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
            else if (!TryResolveDestination(network, destination, out var center))
            {
                data.ControlStatus = $"NO TARGET: barcode {destination.ToString(CultureInfo.InvariantCulture)} not on track";
            }
            else
            {
                setpoint = DriveToTarget(network, center, destination, fast, slow,
                    SlowApproachDistance.ReadInteger(image) * 0.001f, okWindowMeters, data);
            }

            inverter.SetpointSpeedMetersPerSecond = setpoint;
            ApplyRamp(Ramp.ReadInteger(image) * 0.001f);
        }

        // Fast or slow towards the target, zero once it is reached or passed. Returns the signed setpoint.
        private float DriveToTarget(TrackNetwork network, TrackLocation center, int destination, float fast, float slow,
            float slowApproachMeters, float okWindowMeters, TrolleyInterfaceData data)
        {
            var limit = network.TotalLengthMeters + 1f;
            if (!hasMove || moveDestination != destination)
            {
                var ahead = network.TryGetDistanceAhead(trolley.Edge, trolley.SimulationPositionMeters, center, limit,
                    okWindowMeters, out var forwardDistance);
                var behind = network.TryGetDistanceBehind(trolley.Edge, trolley.SimulationPositionMeters, trolley.Trail, center, limit,
                    okWindowMeters, out var backwardDistance);
                if (!ahead && !behind)
                {
                    hasMove = false;
                    data.ControlStatus = "NO ROUTE: target not on the route ahead or behind";
                    return 0f;
                }

                // A tie goes forward.
                moveReverse = behind && (!ahead || backwardDistance < forwardDistance);
                moveDestination = destination;
                hasMove = true;
                moveArrived = false;
                movePassed = false;
                lastDistance = float.PositiveInfinity;
            }

            if (!moveArrived && !movePassed)
            {
                var reachable = TryGetDistance(network, center, moveReverse, limit, okWindowMeters, out var distance);
                if (reachable && distance <= okWindowMeters)
                    moveArrived = true;
                else if (!reachable || distance > lastDistance + PassedMarginMeters)
                {
                    // Passed the target: still in position when it is within the window (at least 2 mm, so a window of 0 does not
                    // turn every stop at the target into an overshoot).
                    var passedBy = TryGetDistance(network, center, !moveReverse, limit, 0f, out var back) ? back : float.PositiveInfinity;
                    if (passedBy <= Mathf.Max(okWindowMeters, 0.002f))
                        moveArrived = true;
                    else
                        movePassed = true;
                }
                else
                    lastDistance = distance;
            }

            if (moveArrived)
            {
                data.ControlStatus = "ARRIVED";
                return 0f;
            }
            if (movePassed)
            {
                var overshoot = TryGetDistance(network, center, !moveReverse, limit, 0f, out var back)
                    ? back.ToString("F3", CultureInfo.InvariantCulture)
                    : "?";
                data.ControlStatus = $"PASSED the target by {overshoot} m, not returning (change DestPos or switch the drive off and on)";
                return 0f;
            }

            var isSlow = lastDistance <= slowApproachMeters;
            var speed = isSlow ? slow : fast;
            data.ControlStatus = $"MOVING {(moveReverse ? "REVERSE " : string.Empty)}({(isSlow ? "slow" : "fast")}): " +
                                 $"{lastDistance.ToString("F2", CultureInfo.InvariantCulture)} m to go";
            return moveReverse ? -speed : speed;
        }

        private bool TryGetDistance(TrackNetwork network, TrackLocation center, bool reverse, float limit, float toleranceMeters,
            out float distance)
        {
            return reverse
                ? network.TryGetDistanceBehind(trolley.Edge, trolley.SimulationPositionMeters, trolley.Trail, center, limit,
                    toleranceMeters, out distance)
                : network.TryGetDistanceAhead(trolley.Edge, trolley.SimulationPositionMeters, center, limit,
                    toleranceMeters, out distance);
        }

        // Like the ramps of a SEW MOVIFIT frequency inverter: SetRamp is the time to change the speed by the reference speed (the
        // trolley type's maximum speed, 1500 mm/s, as 3000 rpm is for SEW). The slope is constant, so a smaller speed change takes
        // proportionally less time. The same ramp applies when speeding up, slowing down and reversing.
        private void ApplyRamp(float rampSeconds)
        {
            var inverter = trolley.Inverter;
            if (rampSeconds <= 0f)
            {
                inverter.AccelerationMetersPerSecondSquared = trolley.AccelerationMetersPerSecondSquared;
                inverter.DecelerationMetersPerSecondSquared = trolley.DecelerationMetersPerSecondSquared;
                return;
            }

            var rate = trolley.TrolleyType.MaximumSpeedMetersPerSecond / rampSeconds;
            inverter.AccelerationMetersPerSecondSquared = rate;
            inverter.DecelerationMetersPerSecondSquared = rate;
        }

        private bool TryResolveDestination(TrackNetwork network, int destination, out TrackLocation center)
        {
            if (cachedNetwork != network || cachedDestination != destination)
            {
                cachedNetwork = network;
                cachedDestination = destination;
                cachedDestinationValid = false;
                if (destination >= 0 && network.TryFindBarcode(destination.ToString(CultureInfo.InvariantCulture), out var reader, out _))
                {
                    cachedCenter = network.ResolveOffset(reader.Edge, reader.Meters,
                        -trolley.TrolleyType.BarcodeReaderMountingPositionMeters.z, null);
                    cachedDestinationValid = true;
                }
            }

            center = cachedCenter;
            return cachedDestinationValid;
        }
    }
}
