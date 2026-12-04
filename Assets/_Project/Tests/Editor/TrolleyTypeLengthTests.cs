using System;
using IndustrialConveyor.Simulation.TrolleyTypes;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace IndustrialConveyor.Tests
{
    public sealed class TrolleyTypeLengthTests
    {
        private const string TemplatePath = "Assets/_Project/ScriptableObjects/TrolleyTypes/TrolleyType_3m.asset";

        [Test]
        public void CreateWithLength_BuildsAValidTypeForAnyLengthFromTheTemplate()
        {
            var template = AssetDatabase.LoadAssetAtPath<TrolleyTypeDefinition>(TemplatePath);
            Assert.IsNotNull(template, TemplatePath);

            var type = TrolleyTypeDefinition.CreateWithLength(template, 4.7f);
            try
            {
                Assert.AreEqual(4.7f, type.BodyLengthMeters, 1e-5f);
                Assert.AreEqual(0.9f * 4.7f - 0.3f, type.WheelbaseMeters, 1e-5f);
                Assert.AreEqual("4700 mm", type.DisplayName);
                Assert.AreEqual("TROLLEY-4700MM", type.TypeId);
                Assert.AreEqual(template.MaximumSpeedMetersPerSecond, type.MaximumSpeedMetersPerSecond);
                Assert.AreSame(template.BodyPrefab, type.BodyPrefab);
                Assert.IsTrue(type.TryValidate(out var error), error);
                Assert.AreEqual(3f, template.BodyLengthMeters, "The template asset is not changed.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(type);
            }
        }

        [Test]
        public void CreateWithLength_KeepsTheValuesOfTheTemplateLengthAndRoundsMillimeters()
        {
            var template = AssetDatabase.LoadAssetAtPath<TrolleyTypeDefinition>(TemplatePath);
            var same = TrolleyTypeDefinition.CreateWithLength(template, 3f);
            var odd = TrolleyTypeDefinition.CreateWithLength(template, 3.456f);
            try
            {
                Assert.AreEqual(template.WheelbaseMeters, same.WheelbaseMeters, 1e-5f);
                Assert.AreEqual(template.BarcodeReaderMountingPositionMeters.z, same.BarcodeReaderMountingPositionMeters.z, 1e-5f);
                Assert.AreEqual("3456 mm", odd.DisplayName);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(same);
                UnityEngine.Object.DestroyImmediate(odd);
            }
        }

        [TestCase(0.1f)]
        [TestCase(30f)]
        [TestCase(float.NaN)]
        public void CreateWithLength_RejectsLengthsOutsideTheSupportedRange(float meters)
        {
            var template = AssetDatabase.LoadAssetAtPath<TrolleyTypeDefinition>(TemplatePath);
            Assert.Throws<ArgumentOutOfRangeException>(() => TrolleyTypeDefinition.CreateWithLength(template, meters));
        }
    }
}
