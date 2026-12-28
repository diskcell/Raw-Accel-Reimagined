using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

namespace RawAccelModern
{
    internal sealed class GlobalHotkeyService : IDisposable
    {
        internal const int HotkeyMessage = 0x0312;
        private const int HotkeyId = 1;
        private const uint CtrlShift = 0x0006;
        private const uint NoRepeat = 0x4000;
        private readonly IntPtr window;
        private int registeredDigit;

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr window, int id);

        [DllImport("user32.dll")]
        private static extern bool IsWindowEnabled(IntPtr window);

        internal GlobalHotkeyService(IntPtr window)
        {
            this.window = window;
        }

        internal bool CanSwitchProfiles { get { return IsWindowEnabled(window); } }

        internal bool TryRegister(int digit)
        {
            if (digit < 1 || digit > 9) return false;
            if (registeredDigit == digit) return true;
            int previous = registeredDigit;
            Unregister();
            if (RegisterHotKey(window, HotkeyId, CtrlShift | NoRepeat, (uint)('0' + digit)))
            {
                registeredDigit = digit;
                return true;
            }
            if (previous != 0 && RegisterHotKey(window, HotkeyId, CtrlShift | NoRepeat, (uint)('0' + previous)))
                registeredDigit = previous;
            return false;
        }

        internal bool MatchesMessage(IntPtr id, IntPtr keyData)
        {
            return registeredDigit != 0 && id.ToInt64() == HotkeyId &&
                (keyData.ToInt64() & 0x000f) == CtrlShift &&
                ((keyData.ToInt64() >> 16) & 0xffff) == '0' + registeredDigit;
        }

        internal void Unregister()
        {
            if (registeredDigit == 0) return;
            UnregisterHotKey(window, HotkeyId);
            registeredDigit = 0;
        }

        public void Dispose()
        {
            Unregister();
        }

        internal static string Format(int digit)
        {
            if (digit < 1 || digit > 9) throw new ArgumentOutOfRangeException("digit");
            return "Ctrl+Shift+" + digit.ToString(CultureInfo.InvariantCulture);
        }

        internal static bool TryParse(string text, out int digit)
        {
            digit = 0;
            if (String.IsNullOrWhiteSpace(text)) return false;
            string[] parts = text.Split('+');
            if (parts.Length != 3) return false;
            string first = parts[0].Trim();
            string second = parts[1].Trim();
            bool hasModifiers =
                (String.Equals(first, "Ctrl", StringComparison.OrdinalIgnoreCase) && String.Equals(second, "Shift", StringComparison.OrdinalIgnoreCase)) ||
                (String.Equals(first, "Shift", StringComparison.OrdinalIgnoreCase) && String.Equals(second, "Ctrl", StringComparison.OrdinalIgnoreCase));
            string key = parts[2].Trim();
            if (!hasModifiers || key.Length != 1 || key[0] < '1' || key[0] > '9') return false;
            digit = key[0] - '0';
            return true;
        }

        internal static string NextProfile(IList<string> profiles, string active)
        {
            if (profiles.Count == 0) return null;
            for (int i = 0; i < profiles.Count; i++)
                if (String.Equals(profiles[i], active, StringComparison.OrdinalIgnoreCase))
                    return profiles[(i + 1) % profiles.Count];
            return profiles[0];
        }
    }
}
