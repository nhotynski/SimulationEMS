using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace IndustrialConveyor.Simulation.Logic
{
    /// <summary>One row of the height table of a <see cref="TrolleyLift"/>: where the trolley reads a barcode, the platform goes to a height.</summary>
    public sealed class LiftStep
    {
        /// <summary>Gets or sets the barcode (mm) that starts this row; -1 switches the row off.</summary>
        public int Barcode { get; set; } = -1;

        /// <summary>Gets or sets the height the platform drives to (mm above the lowest position, 0 = down).</summary>
        public int HeightMillimeters { get; set; }

        /// <summary>Gets or sets the speed of the platform movement in mm/s.</summary>
        public int SpeedMillimetersPerSecond { get; set; } = TrolleyLift.DefaultSpeedMillimetersPerSecond;

        /// <summary>Gets whether the row is used.</summary>
        public bool IsActive => Barcode >= 0;
    }

    /// <summary>
    /// The height profile: a table of rows (<see cref="LiftStep"/>) and the speed of the manual DOWN / UP commands. It is common to
    /// all lifting trolleys; a trolley follows it only while <see cref="TrolleyLift.UseHeightProfile"/> is on.
    /// </summary>
    public sealed class LiftHeightProfile
    {
        private const string DefaultKey = "LiftHeightProfile";

        private readonly string key;
        private readonly LiftStep[] steps = new LiftStep[TrolleyLift.StepCount];

        /// <summary>Creates an empty profile (every row off); <paramref name="key"/> is the PlayerPrefs key of the saved profile.</summary>
        public LiftHeightProfile(string key = DefaultKey)
        {
            this.key = key;
            for (var index = 0; index < steps.Length; index++)
                steps[index] = new LiftStep();
        }

        /// <summary>Gets the rows of the table.</summary>
        public IReadOnlyList<LiftStep> Steps => steps;

        /// <summary>Gets or sets the speed of the DOWN and UP commands in mm/s.</summary>
        public int ManualSpeedMillimetersPerSecond { get; set; } = TrolleyLift.DefaultSpeedMillimetersPerSecond;

        /// <summary>Gets whether a profile is saved (it is kept between runs).</summary>
        public bool HasSaved => PlayerPrefs.HasKey(key);

        /// <summary>Saves the table and the DOWN/UP speed; <see cref="Load"/> restores them, also in the next run.</summary>
        public void Save()
        {
            var text = new StringBuilder();
            text.Append(ManualSpeedMillimetersPerSecond.ToString(CultureInfo.InvariantCulture));
            foreach (var step in steps)
            {
                text.Append(';').Append(step.Barcode.ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(step.HeightMillimeters.ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(step.SpeedMillimetersPerSecond.ToString(CultureInfo.InvariantCulture));
            }
            PlayerPrefs.SetString(key, text.ToString());
            PlayerPrefs.Save();
        }

        /// <summary>
        /// Loads the saved profile (call from Awake or Start, not from a field initializer). Returns false and changes nothing
        /// when no valid profile is saved.
        /// </summary>
        public bool Load()
        {
            var parts = PlayerPrefs.GetString(key, string.Empty).Split(';');
            if (parts.Length != steps.Length + 1 || !TryParse(parts[0], out var manualSpeed))
                return false;

            var loaded = new int[steps.Length][];
            for (var index = 0; index < steps.Length; index++)
            {
                var values = parts[index + 1].Split(',');
                if (values.Length != 3 || !TryParse(values[0], out var barcode) || !TryParse(values[1], out var height) ||
                    !TryParse(values[2], out var speed))
                    return false;
                loaded[index] = new[] { barcode, height, speed };
            }

            ManualSpeedMillimetersPerSecond = manualSpeed;
            for (var index = 0; index < steps.Length; index++)
            {
                steps[index].Barcode = loaded[index][0];
                steps[index].HeightMillimeters = loaded[index][1];
                steps[index].SpeedMillimetersPerSecond = loaded[index][2];
            }
            return true;
        }

        /// <summary>Removes the saved profile (the table in use stays as it is).</summary>
        public void ClearSaved()
        {
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }

        private static bool TryParse(string text, out int value)
        {
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }
    }

    /// <summary>
    /// The lowering platform of a lifting trolley. Its position is the height of the platform in mm: it is at the top limit
    /// (<see cref="TopMillimeters"/>, typed when the trolley is created) when the trolley is new and gets smaller while the
    /// platform is lowered; 0 is the bottom. The platform moves to a target at a constant speed.
    ///
    /// The platform only moves while <see cref="UseHeightProfile"/> is on (off by default). Then it is started either by the
    /// operator (<see cref="Down"/>, <see cref="Up"/>, <see cref="Stop"/>) or by the <see cref="LiftHeightProfile"/>: when the
    /// barcode under the trolley's reader passes the barcode of a row, the platform drives to the height of that row at the speed
    /// of that row. While it is off the platform is held at the top, so the trolley is never lowered.
    /// </summary>
    public sealed class TrolleyLift
    {
        /// <summary>Gets the number of rows of the height table.</summary>
        public const int StepCount = 10;

        /// <summary>Gets the speed of the platform in mm/s when nothing else is typed.</summary>
        public const int DefaultSpeedMillimetersPerSecond = 120;

        /// <summary>Gets the highest top limit that can be typed, in mm.</summary>
        public const int MaximumTopMillimeters = 20000;

        /// <summary>Gets the highest speed that can be typed, in mm/s.</summary>
        public const int MaximumSpeedMillimetersPerSecond = 5000;

        // A bigger change of the barcode between two cycles is a jump (the trolley was moved or the strip changed), not driving.
        private const float MaximumBarcodeJumpMillimeters = 1000f;

        private int previousBarcode = -1;

        /// <summary>Creates a platform with its top limit in mm; it starts at the top.</summary>
        public TrolleyLift(int topMillimeters)
        {
            if (topMillimeters < 1 || topMillimeters > MaximumTopMillimeters)
                throw new ArgumentOutOfRangeException(nameof(topMillimeters),
                    $"The top limit of the lift must be between 1 and {MaximumTopMillimeters} mm.");

            TopMillimeters = topMillimeters;
            PositionMillimeters = topMillimeters;
            TargetMillimeters = topMillimeters;
            SpeedMillimetersPerSecond = DefaultSpeedMillimetersPerSecond;
        }

        /// <summary>Gets the top limit of the platform in mm.</summary>
        public int TopMillimeters { get; }

        /// <summary>Gets or sets whether the platform follows the height profile; when off it stays at the top.</summary>
        public bool UseHeightProfile { get; set; }

        /// <summary>Gets the current height of the platform in mm.</summary>
        public float PositionMillimeters { get; private set; }

        /// <summary>Gets the height the platform is driving to, in mm.</summary>
        public float TargetMillimeters { get; private set; }

        /// <summary>Gets the speed of the current movement in mm/s.</summary>
        public float SpeedMillimetersPerSecond { get; private set; }

        /// <summary>Gets whether the platform is on its way to the target.</summary>
        public bool IsMoving => !Mathf.Approximately(PositionMillimeters, TargetMillimeters);

        /// <summary>Gets how far the platform is below the top limit, in meters.</summary>
        public float DropMeters => (TopMillimeters - PositionMillimeters) * 0.001f;

        /// <summary>Gets what the platform is doing, as text for the window.</summary>
        public string Status { get; private set; } = "AT TOP";

        /// <summary>Drives the platform to a height (limited to 0 - top) at a speed in mm/s.</summary>
        public void MoveTo(float heightMillimeters, float speedMillimetersPerSecond)
        {
            if (float.IsNaN(heightMillimeters) || float.IsNaN(speedMillimetersPerSecond))
                return;

            TargetMillimeters = Mathf.Clamp(heightMillimeters, 0f, TopMillimeters);
            SpeedMillimetersPerSecond = Mathf.Clamp(speedMillimetersPerSecond, 1f, MaximumSpeedMillimetersPerSecond);
            UpdateStatus();
        }

        /// <summary>Lowers the platform to the bottom at the given speed.</summary>
        public void Down(float speedMillimetersPerSecond)
        {
            MoveTo(0f, speedMillimetersPerSecond);
        }

        /// <summary>Raises the platform to the top limit at the given speed.</summary>
        public void Up(float speedMillimetersPerSecond)
        {
            MoveTo(TopMillimeters, speedMillimetersPerSecond);
        }

        /// <summary>Stops the platform where it is.</summary>
        public void Stop()
        {
            TargetMillimeters = PositionMillimeters;
            UpdateStatus();
        }

        /// <summary>Puts the platform back to the top and forgets the barcode that was read.</summary>
        public void Reset()
        {
            PositionMillimeters = TopMillimeters;
            TargetMillimeters = TopMillimeters;
            previousBarcode = -1;
            UpdateStatus();
        }

        /// <summary>
        /// Runs one cycle: starts the rows of <paramref name="profile"/> whose barcode the trolley has just passed
        /// (<paramref name="barcode"/> is the barcode under its reader, -1 without code strip) and moves the platform. When several
        /// rows are passed in one cycle the last row of the table wins. Without <see cref="UseHeightProfile"/> the platform is
        /// brought back to the top at the manual speed of the profile and nothing starts it.
        /// </summary>
        public void Update(int barcode, float deltaTimeSeconds, LiftHeightProfile profile)
        {
            StartPassedRows(barcode, profile);
            if (!UseHeightProfile && (PositionMillimeters < TopMillimeters || TargetMillimeters < TopMillimeters))
                Up(profile != null ? profile.ManualSpeedMillimetersPerSecond : DefaultSpeedMillimetersPerSecond);
            if (deltaTimeSeconds > 0f)
                Advance(deltaTimeSeconds);
        }

        private void StartPassedRows(int barcode, LiftHeightProfile profile)
        {
            var previous = previousBarcode;
            previousBarcode = barcode;
            if (!UseHeightProfile || profile == null || barcode < 0 || previous < 0 || barcode == previous ||
                Mathf.Abs(barcode - previous) > MaximumBarcodeJumpMillimeters)
                return;

            var forward = barcode > previous;
            foreach (var step in profile.Steps)
            {
                if (!step.IsActive)
                    continue;

                var passed = forward
                    ? step.Barcode > previous && step.Barcode <= barcode
                    : step.Barcode < previous && step.Barcode >= barcode;
                if (passed)
                    MoveTo(step.HeightMillimeters, step.SpeedMillimetersPerSecond);
            }
        }

        private void Advance(float deltaTimeSeconds)
        {
            if (IsMoving)
            {
                PositionMillimeters = Mathf.MoveTowards(PositionMillimeters, TargetMillimeters,
                    SpeedMillimetersPerSecond * deltaTimeSeconds);
                UpdateStatus();
            }
        }

        private void UpdateStatus()
        {
            if (IsMoving)
            {
                Status = (TargetMillimeters < PositionMillimeters ? "LOWERING" : "RAISING") +
                         $" to {TargetMillimeters.ToString("F0", CultureInfo.InvariantCulture)} mm at " +
                         $"{SpeedMillimetersPerSecond.ToString("F0", CultureInfo.InvariantCulture)} mm/s";
            }
            else if (PositionMillimeters >= TopMillimeters)
                Status = "AT TOP";
            else if (PositionMillimeters <= 0f)
                Status = "AT BOTTOM";
            else
                Status = "STOPPED";
        }
    }
}
