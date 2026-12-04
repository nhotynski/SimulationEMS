using IndustrialConveyor.Simulation.Logic;
using NUnit.Framework;

namespace IndustrialConveyor.Tests
{
    public sealed class FrequencyInverterTests
    {
        [Test]
        public void Calculate_FollowsTheSetpointWithItsRampsInBothDirections()
        {
            var inverter = new FrequencyInverter(1.5f, 0.5f, 1f) { SetpointSpeedMetersPerSecond = 1f };

            Assert.AreEqual(0.05f, inverter.Calculate(0.1f), 1e-5f, "Accelerates with the acceleration ramp.");

            inverter.ActualSpeedMetersPerSecond = 1f;
            inverter.SetpointSpeedMetersPerSecond = -1f;
            Assert.AreEqual(0.9f, inverter.Calculate(0.1f), 1e-5f, "Reversing first slows down with the deceleration ramp.");

            inverter.ActualSpeedMetersPerSecond = -1f;
            inverter.SetpointSpeedMetersPerSecond = -9f;
            Assert.AreEqual(-1.05f, inverter.Calculate(0.1f), 1e-5f);
            inverter.ActualSpeedMetersPerSecond = -1.5f;
            Assert.AreEqual(-1.5f, inverter.Calculate(0.1f), 1e-5f, "Never faster than the maximum speed.");
        }

        [Test]
        public void Calculate_RespectsTheTrackSpeedLimitsAndForceStop()
        {
            var inverter = new FrequencyInverter(1.5f, 1f, 1f)
            {
                SetpointSpeedMetersPerSecond = 1.5f,
                ActualSpeedMetersPerSecond = 1f,
                ForwardSpeedLimitMetersPerSecond = 0.5f
            };
            Assert.AreEqual(0.9f, inverter.Calculate(0.1f), 1e-5f, "Brakes towards the forward limit.");

            inverter.SetpointSpeedMetersPerSecond = -1.5f;
            inverter.ActualSpeedMetersPerSecond = -0.5f;
            inverter.ReverseSpeedLimitMetersPerSecond = 0.5f;
            Assert.AreEqual(-0.5f, inverter.Calculate(0.1f), 1e-5f, "A reverse limit does not touch the forward limit.");

            inverter.ForceStop = true;
            Assert.AreEqual(-0.4f, inverter.Calculate(0.1f), 1e-5f, "A forced stop brakes to zero.");
            Assert.AreEqual(-1.5f, inverter.SetpointSpeedMetersPerSecond, "The setpoint itself is kept.");
        }
    }
}
