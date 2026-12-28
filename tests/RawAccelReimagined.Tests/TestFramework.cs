using System;
using System.Collections.Generic;

namespace RawAccelReimagined.Tests
{
    /// <summary>Minimal dependency-free test harness (no NuGet packages, no external test SDK).</summary>
    internal static class Test
    {
        private static int passed;
        private static int failed;

        internal static int Passed { get { return passed; } }
        internal static int Failed { get { return failed; } }

        internal static void Run(string name, Action body)
        {
            try
            {
                body();
                passed++;
                Console.WriteLine("  ok    " + name);
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine("  FAIL  " + name + ": " + ex.Message);
            }
        }
    }

    internal static class Check
    {
        internal static void True(bool condition, string what)
        {
            if (!condition) throw new Exception(what + ": expected true");
        }

        internal static void False(bool condition, string what)
        {
            if (condition) throw new Exception(what + ": expected false");
        }

        internal static void Equal<T>(T expected, T actual, string what)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new Exception(what + ": expected <" + Format(expected) + "> but was <" + Format(actual) + ">");
        }

        internal static void Near(double expected, double actual, string what, double tolerance)
        {
            if (Double.IsNaN(actual) || Math.Abs(expected - actual) > tolerance)
                throw new Exception(what + ": expected " + expected.ToString("R") + " +/- " + tolerance.ToString("R") + " but was " + actual.ToString("R"));
        }

        internal static void SequenceEqual(IList<double> expected, IList<double> actual, string what)
        {
            if (actual == null) throw new Exception(what + ": sequence was null");
            Equal(expected.Count, actual.Count, what + " (count)");
            for (int i = 0; i < expected.Count; i++) Near(expected[i], actual[i], what + "[" + i + "]", 1e-12);
        }

        internal static TException Throws<TException>(Action action, string what) where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException ex)
            {
                return ex;
            }
            catch (Exception ex)
            {
                throw new Exception(what + ": expected " + typeof(TException).Name + " but got " + ex.GetType().Name);
            }
            throw new Exception(what + ": expected " + typeof(TException).Name + " but no exception was thrown");
        }

        internal static void ThrowsNothing(Action action, string what)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                throw new Exception(what + ": unexpected " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static string Format(object value)
        {
            return value == null ? "(null)" : value.ToString();
        }
    }
}
