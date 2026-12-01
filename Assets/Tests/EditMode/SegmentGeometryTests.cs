using NUnit.Framework;
using UnityEngine;
using HapticResearch.Geometry;

namespace HapticResearch.Tests
{
    // Test della matematica del segmento (Level 3). Girano in EditMode: Window > General > Test Runner.
    public class SegmentGeometryTests
    {
        // Segmento di 0.6 m centrato sul tavolo, A a sinistra e B a destra.
        private static readonly Vector3 A = new Vector3(-0.3f, 0.85f, 0f);
        private static readonly Vector3 B = new Vector3(0.3f, 0.85f, 0f);

        [Test]
        public void Length_IsDistanceBetweenEndpoints()
        {
            Assert.AreEqual(0.6f, new SegmentAxis(A, B).Length, 1e-5f);
        }

        [Test]
        public void ParameterOf_EndpointsAndMidpoint()
        {
            var axis = new SegmentAxis(A, B);
            Assert.AreEqual(0f, axis.ParameterOf(A), 1e-5f);
            Assert.AreEqual(1f, axis.ParameterOf(B), 1e-5f);
            Assert.AreEqual(0.5f, axis.ParameterOf(new Vector3(0f, 1.2f, 0.1f)), 1e-5f); // l'altezza e il lato non contano
        }

        [Test]
        public void ParameterOf_IsNotClamped()
        {
            var axis = new SegmentAxis(A, B);
            Assert.Less(axis.ParameterOf(new Vector3(-0.6f, 0.85f, 0f)), 0f);
            Assert.Greater(axis.ParameterOf(new Vector3(0.6f, 0.85f, 0f)), 1f);
        }

        [Test]
        public void LateralDistance_IsPerpendicularAndAlwaysPositive()
        {
            var axis = new SegmentAxis(A, B);
            Assert.AreEqual(0.05f, axis.LateralDistance(new Vector3(0.1f, 0.9f, 0.05f)), 1e-5f);
            Assert.AreEqual(0.05f, axis.LateralDistance(new Vector3(0.1f, 0.9f, -0.05f)), 1e-5f);
        }

        [Test]
        public void PointAt_ReturnsPointOnAxisAtGivenHeight()
        {
            var axis = new SegmentAxis(A, B);
            var p = axis.PointAt(0.25f, 0.9f);
            Assert.AreEqual(-0.15f, p.x, 1e-5f);
            Assert.AreEqual(0.9f, p.y, 1e-5f);
            Assert.AreEqual(0f, p.z, 1e-5f);
        }

        [Test]
        public void Works_WhenAxisIsRotated()
        {
            // A a destra di B e inclinato: la proiezione resta corretta.
            var axis = new SegmentAxis(new Vector3(0.3f, 0.85f, 0.4f), new Vector3(-0.3f, 0.85f, -0.4f));
            Assert.AreEqual(1.0f, axis.Length, 1e-5f);
            Assert.AreEqual(0.5f, axis.ParameterOf(Vector3.zero), 1e-5f);
            Assert.AreEqual(0f, axis.LateralDistance(Vector3.zero), 1e-5f);
        }

        [Test]
        public void DegenerateSegment_IsInvalidAndDoesNotThrow()
        {
            var axis = new SegmentAxis(A, A);
            Assert.IsFalse(axis.IsValid);
            Assert.AreEqual(0f, axis.ParameterOf(B));
        }

        [Test]
        public void ClampT_KeepsMarginFromEndpoints()
        {
            // 6 cm di margine su 60 cm = 0.1 da ciascun estremo
            Assert.AreEqual(0.1f, SegmentMath.ClampT(-1f, 0.6f, 0.06f), 1e-5f);
            Assert.AreEqual(0.9f, SegmentMath.ClampT(2f, 0.6f, 0.06f), 1e-5f);
            Assert.AreEqual(0.4f, SegmentMath.ClampT(0.4f, 0.6f, 0.06f), 1e-5f);
        }

        [Test]
        public void ClampT_HugeMarginCollapsesToMiddle()
        {
            Assert.AreEqual(0.5f, SegmentMath.ClampT(0.9f, 0.6f, 10f), 1e-5f);
        }

        [Test]
        public void Lengths_SumToTotal()
        {
            Assert.AreEqual(0.6f, SegmentMath.LeftLength(0.6f, 0.35f) + SegmentMath.RightLength(0.6f, 0.35f), 1e-5f);
            Assert.AreEqual(0.21f, SegmentMath.LeftLength(0.6f, 0.35f), 1e-5f);
        }

        [Test]
        public void TickIndex_ChangesEveryTickSpacing()
        {
            Assert.AreEqual(0, SegmentMath.TickIndex(0.049f, 0.05f));
            Assert.AreEqual(1, SegmentMath.TickIndex(0.051f, 0.05f));
            Assert.AreEqual(-1, SegmentMath.TickIndex(-0.01f, 0.05f));
            Assert.AreEqual(0, SegmentMath.TickIndex(0.3f, 0f)); // spacing 0 = tacche spente
        }

        [Test]
        public void Tolerance_UsesMetersNotParameter()
        {
            // Punto medio di un segmento da 60 cm: 1.5 cm di errore sta in 2 cm, 2.5 cm no.
            Assert.IsTrue(SegmentMath.IsWithinTolerance(0.6f, 0.5f + 0.015f / 0.6f, 0.5f, 0.02f));
            Assert.IsFalse(SegmentMath.IsWithinTolerance(0.6f, 0.5f + 0.025f / 0.6f, 0.5f, 0.02f));
        }

        [Test]
        public void LeftIsLonger_OnlyPastTheMiddle()
        {
            Assert.IsTrue(SegmentMath.LeftIsLonger(0.65f));
            Assert.IsFalse(SegmentMath.LeftIsLonger(0.35f));
            Assert.IsFalse(SegmentMath.LeftIsLonger(0.5f));
        }
    }
}
