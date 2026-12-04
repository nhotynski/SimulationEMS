using UnityEngine;

namespace IndustrialConveyor.Simulation.Logic
{
    /// <summary>
    /// Internal settings of the trolley logic. They are not part of the PLC interface image and are common to every trolley.
    /// The values are kept between runs.
    /// </summary>
    public sealed class TrolleyInternalSettings
    {
        /// <summary>Gets the default in-position window in millimeters.</summary>
        public const int DefaultOkWindowMillimeters = 10;

        /// <summary>Gets the largest in-position window that can be entered, in millimeters.</summary>
        public const int MaximumOkWindowMillimeters = 1000;

        private const string OkWindowKey = "TrolleyInternal.OkWindowMm";

        private int okWindowMillimeters = DefaultOkWindowMillimeters;

        /// <summary>
        /// Gets or sets the in-position window in millimeters: the trolley counts as arrived, and is commanded to stop, when it is
        /// this close to its target (or has passed it by this much). 0 means it stops when it reaches the target.
        /// </summary>
        public int OkWindowMillimeters
        {
            get => okWindowMillimeters;
            set => okWindowMillimeters = Mathf.Clamp(value, 0, MaximumOkWindowMillimeters);
        }

        /// <summary>Gets the in-position window in meters.</summary>
        public float OkWindowMeters => okWindowMillimeters * 0.001f;

        /// <summary>Loads the saved settings (the defaults when nothing was saved).</summary>
        public static TrolleyInternalSettings Load()
        {
            return new TrolleyInternalSettings
            {
                OkWindowMillimeters = PlayerPrefs.GetInt(OkWindowKey, DefaultOkWindowMillimeters)
            };
        }

        /// <summary>Saves the settings.</summary>
        public void Save()
        {
            PlayerPrefs.SetInt(OkWindowKey, okWindowMillimeters);
            PlayerPrefs.Save();
        }
    }
}
