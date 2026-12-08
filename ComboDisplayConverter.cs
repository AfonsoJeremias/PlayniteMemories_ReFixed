using System;
using System.Globalization;
using System.Windows.Data;

namespace SharpMemories
{
    /// <summary>"leftstick,rightstick" -> "Left Stick + Right Stick" (shown in the settings list).</summary>
    public class ComboDisplayConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var text = value as string;
            return string.IsNullOrEmpty(text) ? string.Empty : GamepadButtons.ComboStringToDisplay(text);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
