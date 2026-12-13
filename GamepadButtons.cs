using System;
using System.Collections.Generic;
using System.Linq;

namespace SharpMemories
{
    public enum GamepadBrand { Generic, Xbox, PlayStation, Nintendo }

    /// <summary>
    /// Button names follow SDL's standard gamepad layout (same names as the
    /// Gamepad-Screenshot config.ini): a, b, x, y, back, guide, start, leftstick,
    /// rightstick, leftshoulder, rightshoulder, dpup/dpdown/dpleft/dpright, misc1,
    /// paddle1-4, touchpad, misc2-6. Aliases: share, xbox, capture, create, ps, home.
    /// </summary>
    public static class GamepadButtons
    {
        // Index == SDL_GamepadButton value
        private static readonly string[] CanonicalNames =
        {
            "a", "b", "x", "y", "back", "guide", "start", "leftstick", "rightstick",
            "leftshoulder", "rightshoulder", "dpup", "dpdown", "dpleft", "dpright",
            "misc1", "paddle1", "paddle2", "paddle3", "paddle4", "touchpad",
            "misc2", "misc3", "misc4", "misc5", "misc6"
        };

        public const int ButtonCount = 26;
        public const int Back = 4;
        public const int Guide = 5;
        public const int Misc1 = 15;
        public const int MaxComboButtons = 4;

        private static readonly Dictionary<string, int> Aliases = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "share", Misc1 }, { "capture", Misc1 },
            { "xbox", Guide }, { "ps", Guide }, { "home", Guide },
            { "create", Back }, { "select", Back }, { "view", Back }
        };

        public static int Parse(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return -1;
            name = name.Trim();
            if (Aliases.TryGetValue(name, out int alias)) return alias;
            for (int i = 0; i < CanonicalNames.Length; i++)
            {
                if (string.Equals(CanonicalNames[i], name, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        public static string Name(int button) =>
            button >= 0 && button < CanonicalNames.Length ? CanonicalNames[button] : "unknown";

        /// <summary>Parses "leftstick,rightstick" into button indices. Returns null if any name is invalid or the list is empty.</summary>
        public static int[] ParseCombo(string combo)
        {
            if (string.IsNullOrWhiteSpace(combo)) return null;
            var result = new List<int>();
            foreach (var part in combo.Split(new[] { ',', '+' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int b = Parse(part);
                if (b < 0) return null;
                if (!result.Contains(b)) result.Add(b);
            }
            if (result.Count == 0 || result.Count > MaxComboButtons) return null;
            return result.ToArray();
        }

        public static string ComboToString(IEnumerable<int> buttons) =>
            string.Join(",", buttons.Select(Name));

        public static string ComboToDisplay(IEnumerable<int> buttons, GamepadBrand brand = GamepadBrand.Generic) =>
            string.Join(" + ", buttons.Select(b => FriendlyName(b, brand)));

        public static string ComboStringToDisplay(string combo)
        {
            var parsed = ParseCombo(combo);
            return parsed == null ? combo : ComboToDisplay(parsed);
        }

        public static GamepadBrand BrandFromType(int sdlGamepadType)
        {
            switch (sdlGamepadType)
            {
                case 2:  // XBOX360
                case 3:  // XBOXONE
                    return GamepadBrand.Xbox;
                case 4:  // PS3
                case 5:  // PS4
                case 6:  // PS5
                    return GamepadBrand.PlayStation;
                case 7:  // SWITCH_PRO
                case 8:  // JOYCON_LEFT
                case 9:  // JOYCON_RIGHT
                case 10: // JOYCON_PAIR
                case 11: // GAMECUBE
                    return GamepadBrand.Nintendo;
                default:
                    return GamepadBrand.Generic;
            }
        }

        /// <summary>
        /// Native screenshot/share button per controller family:
        ///  - Xbox Series / One S: Share button (SDL "misc1")
        ///  - PlayStation: Create (DualSense) / Share (DualShock 4) button (SDL "back")
        ///  - Nintendo Switch Pro: Capture button (SDL "misc1")
        /// </summary>
        public static int[] DefaultShortcut(GamepadBrand brand)
        {
            switch (brand)
            {
                case GamepadBrand.PlayStation: return new[] { Back };
                default: return new[] { Misc1 };
            }
        }

        public static string FriendlyName(int button, GamepadBrand brand)
        {
            bool ps = brand == GamepadBrand.PlayStation;
            bool nin = brand == GamepadBrand.Nintendo;
            switch (button)
            {
                case 0: return ps ? "Cross" : nin ? "B" : "A";
                case 1: return ps ? "Circle" : nin ? "A" : "B";
                case 2: return ps ? "Square" : nin ? "Y" : "X";
                case 3: return ps ? "Triangle" : nin ? "X" : "Y";
                case 4: return ps ? "Create/Share" : nin ? "-" : "View";
                case 5: return ps ? "PS" : nin ? "Home" : "Xbox";
                case 6: return ps ? "Options" : nin ? "+" : "Menu";
                case 7: return ps ? "L3" : "Left Stick";
                case 8: return ps ? "R3" : "Right Stick";
                case 9: return ps ? "L1" : nin ? "L" : "LB";
                case 10: return ps ? "R1" : nin ? "R" : "RB";
                case 11: return "D-Pad Up";
                case 12: return "D-Pad Down";
                case 13: return "D-Pad Left";
                case 14: return "D-Pad Right";
                case 15: return ps ? "Mute" : nin ? "Capture" : "Share";
                case 16: return "Paddle R1";
                case 17: return "Paddle L1";
                case 18: return "Paddle R2";
                case 19: return "Paddle L2";
                case 20: return "Touchpad";
                default: return Name(button);
            }
        }
    }
}
