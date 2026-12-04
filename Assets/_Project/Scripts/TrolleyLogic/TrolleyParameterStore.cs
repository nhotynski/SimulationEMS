using System;
using UnityEngine;

namespace IndustrialConveyor.Simulation.Logic
{
    /// <summary>
    /// Copies the master to EMS parameters (the editable PLC interface image) between trolleys. A remembered set lives until the
    /// program ends; the startup set is kept between runs and is given to every trolley when it is created. Whether a trolley is
    /// driven from the interface is not part of a set and stays off.
    /// </summary>
    public sealed class TrolleyParameterStore
    {
        private const string DefaultStartupKey = "TrolleyParameters.Startup";

        private readonly string startupKey;
        private byte[] remembered;
        private byte[] startup;

        /// <summary>Creates a store; <paramref name="startupKey"/> is the PlayerPrefs key of the startup set.</summary>
        public TrolleyParameterStore(string startupKey = DefaultStartupKey)
        {
            this.startupKey = startupKey;
        }

        /// <summary>Gets whether a set was remembered with <see cref="Remember"/>.</summary>
        public bool HasRemembered => remembered != null;

        /// <summary>Gets the id of the trolley the remembered set was taken from, or null.</summary>
        public string RememberedFrom { get; private set; }

        /// <summary>Gets whether a startup set is saved.</summary>
        public bool HasStartup => startup != null;

        /// <summary>Remembers the parameters of a trolley.</summary>
        public void Remember(byte[] masterToEms, string trolleyId)
        {
            remembered = (byte[])masterToEms.Clone();
            RememberedFrom = trolleyId;
        }

        /// <summary>Copies the remembered parameters into a trolley's image; returns false when nothing was remembered.</summary>
        public bool TryLoadRemembered(byte[] masterToEms)
        {
            if (remembered == null)
                return false;
            Array.Copy(remembered, masterToEms, Math.Min(remembered.Length, masterToEms.Length));
            return true;
        }

        /// <summary>Saves the parameters of a trolley as the startup set.</summary>
        public void SaveStartup(byte[] masterToEms)
        {
            startup = (byte[])masterToEms.Clone();
            PlayerPrefs.SetString(startupKey, Convert.ToBase64String(startup));
            PlayerPrefs.Save();
        }

        /// <summary>Removes the saved startup set.</summary>
        public void ClearStartup()
        {
            startup = null;
            PlayerPrefs.DeleteKey(startupKey);
            PlayerPrefs.Save();
        }

        /// <summary>Loads the saved startup set from PlayerPrefs (call from Awake or Start, not from a field initializer).</summary>
        public void LoadStartup()
        {
            startup = null;
            var text = PlayerPrefs.GetString(startupKey, string.Empty);
            if (string.IsNullOrEmpty(text))
                return;
            try
            {
                startup = Convert.FromBase64String(text);
            }
            catch (FormatException)
            {
                startup = null;
            }
        }

        /// <summary>Copies the startup set into a new trolley's image; does nothing when none is saved.</summary>
        public void ApplyStartup(byte[] masterToEms)
        {
            if (startup != null)
                Array.Copy(startup, masterToEms, Math.Min(startup.Length, masterToEms.Length));
        }
    }
}
