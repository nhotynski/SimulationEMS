using IndustrialConveyor.Simulation.Movement;
using UnityEngine;

namespace IndustrialConveyor.Simulation.Communication
{
    /// <summary>
    /// Mirrors trolley status values into the EMS to master interface image of every trolley. It only writes the image for display;
    /// nothing reads it back, so the simulation is not affected.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TrolleyInterfaceStatus : MonoBehaviour
    {
        private TrolleySimulationManager simulationManager;
        private InterfaceTag actualSpeed;
        private InterfaceTag actualPosition;

        private void Awake()
        {
            simulationManager = GetComponent<TrolleySimulationManager>();
            if (simulationManager == null)
            {
                Debug.LogError($"{nameof(TrolleyInterfaceStatus)} requires {nameof(TrolleySimulationManager)} on the same GameObject.", this);
                enabled = false;
                return;
            }

            actualSpeed = TrolleyInterfaceLayout.FindTag(TrolleyInterfaceLayout.EmsToMaster, "R1002_ActValSpeed");
            actualPosition = TrolleyInterfaceLayout.FindTag(TrolleyInterfaceLayout.EmsToMaster, "I1004_ActPos");
        }

        private void Update()
        {
            var trolleys = simulationManager.Trolleys;
            for (var index = 0; index < trolleys.Count; index++)
                Write(trolleys[index], simulationManager.GetBarcode(trolleys[index]));
        }

        /// <summary>Writes R1002_ActValSpeed (Real, mm/s) and I1004_ActPos (DInt, barcode in mm, -1 without code strip).</summary>
        internal void Write(TrolleyData trolley, int barcodeMillimeters)
        {
            var image = trolley.Interface.EmsToMaster;
            actualSpeed.WriteReal(image, trolley.ActualSpeedMetersPerSecond * 1000f);
            actualPosition.WriteDInt(image, barcodeMillimeters);
        }
    }
}
