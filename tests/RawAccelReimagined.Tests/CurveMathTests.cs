using System;
using System.Collections.Generic;
using RawAccelModern;

namespace RawAccelReimagined.Tests
{
    internal static class CurveMathTests
    {
        internal static void Run()
        {
            Test.Run("ParseNumber accepts dot and comma decimals and falls back on invalid input", delegate
            {
                Check.Near(1.5, CurveMath.ParseNumber("1,5", -9), "comma decimal", 1e-12);
                Check.Near(1.5, CurveMath.ParseNumber("1.5", -9), "dot decimal", 1e-12);
                Check.Near(2.5, CurveMath.ParseNumber(" 2.5 ", -9), "surrounding spaces", 1e-12);
                Check.Near(-9, CurveMath.ParseNumber(null, -9), "null", 1e-12);
                Check.Near(-9, CurveMath.ParseNumber("", -9), "empty", 1e-12);
                Check.Near(-9, CurveMath.ParseNumber("abc", -9), "text", 1e-12);
                Check.Near(0, CurveMath.ParseNumber("0", -9), "zero", 1e-12);
            });

            Test.Run("Clamp limits values to the given range", delegate
            {
                Check.Near(0, CurveMath.Clamp(-1, 0, 10), "below", 1e-12);
                Check.Near(5, CurveMath.Clamp(5, 0, 10), "inside", 1e-12);
                Check.Near(10, CurveMath.Clamp(11, 0, 10), "above", 1e-12);
            });

            Test.Run("SmoothValues returns empty output for empty input", delegate
            {
                Check.Equal(0, CurveMath.SmoothValues(null, 1.0, 0).Count, "null source");
                Check.Equal(0, CurveMath.SmoothValues(new List<double>(), 1.0, 0).Count, "empty source");
            });

            Test.Run("SmoothValues with halfLife 0 and cap 0 is the identity", delegate
            {
                List<double> raw = new List<double> { 3, 5, 10, 34, 46, 13 };
                List<double> result = CurveMath.SmoothValues(raw, 0.0, 0.0);
                Check.SequenceEqual(raw, result, "identity");
            });

            Test.Run("SmoothValues applies the exponential moving average for a half-life", delegate
            {
                List<double> raw = new List<double> { 3, 5, 10 };
                List<double> result = CurveMath.SmoothValues(raw, 1.0, 0.0);
                double blend = 1.0 - Math.Exp(-2.0);
                double expected0 = 3;
                double expected1 = expected0 + (5 - expected0) * blend;
                double expected2 = expected1 + (10 - expected1) * blend;
                Check.Equal(3, result.Count, "count");
                Check.Near(expected0, result[0], "sample 0", 1e-12);
                Check.Near(expected1, result[1], "sample 1", 1e-12);
                Check.Near(expected2, result[2], "sample 2", 1e-12);
            });

            Test.Run("SmoothValues applies the cap to every sample", delegate
            {
                List<double> raw = new List<double> { 3, 5, 10, 34, 46, 13 };
                List<double> result = CurveMath.SmoothValues(raw, 0.0, 10.0);
                Check.SequenceEqual(new List<double> { 3, 5, 10, 10, 10, 10 }, result, "capped");
            });

            Test.Run("AxisArrowLength scales with the base-10 logarithm of the ratio", delegate
            {
                Check.Near(100, CurveMath.AxisArrowLength(1.0, 100), "ratio 1", 1e-12);
                Check.Near(148, CurveMath.AxisArrowLength(10.0, 100), "ratio 10", 1e-12);
                Check.Near(52, CurveMath.AxisArrowLength(0.001, 100), "ratio below 0.1 is clamped to 0.1", 1e-12);
                Check.Near(74, CurveMath.AxisArrowLength(10.0, 50), "custom base length", 1e-12);
            });

            Test.Run("RoundUpChartInputMaximum rounds up to a nice increment", delegate
            {
                Check.Near(50, CurveMath.RoundUpChartInputMaximum(41, 80), "41 -> 50", 1e-12);
                Check.Near(85 + 15, CurveMath.RoundUpChartInputMaximum(85, 80), "85 -> 100", 1e-12);
                Check.Near(200, CurveMath.RoundUpChartInputMaximum(120, 80), "120 -> 200", 1e-12);
                Check.Near(2.5, CurveMath.RoundUpChartInputMaximum(2.3, 80), "2.3 -> 2.5", 1e-12);
                Check.Near(100, CurveMath.RoundUpChartInputMaximum(100, 80), "exact increment", 1e-12);
                Check.Near(80, CurveMath.RoundUpChartInputMaximum(0, 80), "zero -> minimum", 1e-12);
                Check.Near(80, CurveMath.RoundUpChartInputMaximum(-5, 80), "negative -> minimum", 1e-12);
                Check.Near(80, CurveMath.RoundUpChartInputMaximum(Double.NaN, 80), "NaN -> minimum", 1e-12);
                Check.Near(80, CurveMath.RoundUpChartInputMaximum(Double.PositiveInfinity, 80), "infinity -> minimum", 1e-12);
            });

            Test.Run("CurveRatioAt interpolates linearly and clamps the input", delegate
            {
                List<double> curve = new List<double> { 1, 2, 3 };
                Check.Near(1.5, CurveMath.CurveRatioAt(curve, 40.0, 10.0), "input 10", 1e-12);
                Check.Near(2.0, CurveMath.CurveRatioAt(curve, 40.0, 20.0), "input 20", 1e-12);
                Check.Near(1.0, CurveMath.CurveRatioAt(curve, 40.0, -5.0), "input below zero", 1e-12);
                Check.Near(3.0, CurveMath.CurveRatioAt(curve, 40.0, 100.0), "input above maximum", 1e-12);
                Check.Near(2.0, CurveMath.CurveRatioAt(new List<double> { 2 }, 40.0, 20.0), "single sample", 1e-12);
                Check.Near(1.0, CurveMath.CurveRatioAt(null, 40.0, 10.0), "null curve", 1e-12);
                Check.Near(1.0, CurveMath.CurveRatioAt(new List<double>(), 40.0, 10.0), "empty curve", 1e-12);
                Check.Near(1.0, CurveMath.CurveRatioAt(curve, 0.0, 10.0), "zero maximum", 1e-12);
            });

            Test.Run("FindCurvePositionFromOutput picks the sample whose output is closest", delegate
            {
                List<double> curve = new List<double> { 1, 2, 3 };
                double input;
                double ratio;

                CurveMath.FindCurvePositionFromOutput(curve, 40.0, 100.0, out input, out ratio);
                Check.Near(40, input, "output 100 input", 1e-12);
                Check.Near(3, ratio, "output 100 ratio", 1e-12);

                CurveMath.FindCurvePositionFromOutput(curve, 40.0, 38.0, out input, out ratio);
                Check.Near(20, input, "output 38 input", 1e-12);
                Check.Near(2, ratio, "output 38 ratio", 1e-12);

                CurveMath.FindCurvePositionFromOutput(null, 40.0, 100.0, out input, out ratio);
                Check.Near(0, input, "empty curve input", 1e-12);
                Check.Near(1, ratio, "empty curve ratio", 1e-12);

                CurveMath.FindCurvePositionFromOutput(new List<double> { 3 }, 40.0, 100.0, out input, out ratio);
                Check.Near(0, input, "single sample input", 1e-12);
                Check.Near(3, ratio, "single sample ratio", 1e-12);
            });

            Test.Run("TryParseLutPoints parses valid semicolon and newline separated points", delegate
            {
                List<CurvePoint> points;
                Check.True(CurveMath.TryParseLutPoints("0,0; 10,1.5; 40,3", 64, 0.001, out points), "semicolon list");
                Check.Equal(3, points.Count, "count");
                Check.Near(0, points[0].X, "p0.x", 1e-12); Check.Near(0, points[0].Y, "p0.y", 1e-12);
                Check.Near(10, points[1].X, "p1.x", 1e-12); Check.Near(1.5, points[1].Y, "p1.y", 1e-12);
                Check.Near(40, points[2].X, "p2.x", 1e-12); Check.Near(3, points[2].Y, "p2.y", 1e-12);

                Check.True(CurveMath.TryParseLutPoints("0,0\n5,5\r\n10,10", 64, 0.001, out points), "newline list");
                Check.Equal(3, points.Count, "newline count");

                Check.True(CurveMath.TryParseLutPoints("0,0;;10,10;", 64, 0.001, out points), "empty entries ignored");
                Check.Equal(2, points.Count, "empty entries count");
            });

            Test.Run("TryParseLutPoints rejects invalid input", delegate
            {
                List<CurvePoint> points;
                Check.False(CurveMath.TryParseLutPoints(null, 64, 0.001, out points), "null");
                Check.False(CurveMath.TryParseLutPoints("", 64, 0.001, out points), "empty");
                Check.False(CurveMath.TryParseLutPoints("1,2", 64, 0.001, out points), "single point");
                Check.False(CurveMath.TryParseLutPoints("1,2;3,4;2,5", 64, 0.001, out points), "not ascending");
                Check.False(CurveMath.TryParseLutPoints("1,2;3,4", 1, 0.001, out points), "more than maximumPoints");
                Check.False(CurveMath.TryParseLutPoints("-1,2;3,4", 64, 0.001, out points), "negative x");
                Check.False(CurveMath.TryParseLutPoints("1,-2;3,4", 64, 0.001, out points), "negative y");
                Check.False(CurveMath.TryParseLutPoints("0,0;0.0005,1;1,2", 64, 0.001, out points), "gap below minimum");
                Check.False(CurveMath.TryParseLutPoints("NaN,1;2,2", 64, 0.001, out points), "NaN");
                Check.False(CurveMath.TryParseLutPoints("Infinity,1;2,2", 64, 0.001, out points), "infinity");
                Check.False(CurveMath.TryParseLutPoints("1;2", 64, 0.001, out points), "missing comma");
                Check.False(CurveMath.TryParseLutPoints("1,2,3;4,5", 64, 0.001, out points), "too many coordinates");
                Check.Equal(0, points.Count, "no partial points returned on failure");

                List<CurvePoint> many = CurveMath.CreateIdentityLutPoints(1.0, 64);
                Check.Equal(65, many.Count, "65 points built");
                string text = "";
                for (int i = 0; i < many.Count; i++) text += (i > 0 ? ";" : "") + i + "," + i;
                Check.False(CurveMath.TryParseLutPoints(text, 64, 0.001, out points), "65 points exceed the 64 limit");
            });

            Test.Run("NormalizeLutPoints sorts, filters, limits and merges close points", delegate
            {
                List<CurvePoint> source = new List<CurvePoint>
                {
                    new CurvePoint(5, 5), new CurvePoint(0, -1), new CurvePoint(0, 0), new CurvePoint(5, 9), new CurvePoint(2, 1)
                };

                List<CurvePoint> result = CurveMath.NormalizeLutPoints(source, 64, 0.001);
                Check.Equal(3, result.Count, "count");
                Check.Near(0, result[0].X, "r0.x", 1e-12); Check.Near(0, result[0].Y, "r0.y", 1e-12);
                Check.Near(2, result[1].X, "r1.x", 1e-12); Check.Near(1, result[1].Y, "r1.y", 1e-12);
                Check.Near(5, result[2].X, "r2.x", 1e-12); Check.Near(9, result[2].Y, "r2.y (later duplicate wins)", 1e-12);

                List<CurvePoint> limited = CurveMath.NormalizeLutPoints(source, 2, 0.001);
                Check.Equal(2, limited.Count, "limited count");
                Check.Near(0, limited[0].X, "l0.x", 1e-12);
                Check.Near(2, limited[1].X, "l1.x", 1e-12);

                // Points within minimumGap of the previously kept point collapse into that point (chain),
                // and the later point replaces it.
                List<CurvePoint> close = new List<CurvePoint> { new CurvePoint(1, 1), new CurvePoint(1.0005, 7), new CurvePoint(1.001, 3), new CurvePoint(2, 2) };
                List<CurvePoint> merged = CurveMath.NormalizeLutPoints(close, 64, 0.001);
                Check.Equal(2, merged.Count, "close points count");
                Check.Near(1.001, merged[0].X, "close points keep the later value", 1e-12);
                Check.Near(3, merged[0].Y, "close points keep the later value (y)", 1e-12);
                Check.Near(2, merged[1].X, "remaining point after the chain", 1e-12);

                Check.Equal(0, CurveMath.NormalizeLutPoints(null, 64, 0.001).Count, "null input");
                Check.Equal(0, CurveMath.NormalizeLutPoints(new List<CurvePoint>(), 64, 0.001).Count, "empty input");
            });

            Test.Run("CreateIdentityLutPoints builds y = x points", delegate
            {
                List<CurvePoint> points = CurveMath.CreateIdentityLutPoints(5.0, 8);
                Check.Equal(9, points.Count, "count");
                for (int i = 0; i < points.Count; i++)
                {
                    Check.Near(i * 5.0, points[i].X, "x[" + i + "]", 1e-12);
                    Check.Near(i * 5.0, points[i].Y, "y[" + i + "]", 1e-12);
                }

                List<CurvePoint> single = CurveMath.CreateIdentityLutPoints(5.0, 0);
                Check.Equal(1, single.Count, "zero intervals");
                Check.Near(0, single[0].X, "zero intervals x", 1e-12);
            });
        }
    }
}
