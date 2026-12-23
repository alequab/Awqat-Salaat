using AwqatSalaat.Helpers;
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace AwqatSalaat.UI.Converters
{
    public class DecimalConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is decimal number ? number.ToString(CultureInfo.InvariantCulture) : DependencyProperty.UnsetValue;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => DecimalParser.TryParse(value as string, out var number) ? number : DependencyProperty.UnsetValue;
    }
}
