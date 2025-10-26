using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Data;
using System.Windows.Media;
using ValveServerPicker.Enums;

namespace ValveServerPicker.Converters
{
    public class StatusToColorConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is ServerStatus status)
            {
                return status switch
                {
                    ServerStatus.Online => new SolidColorBrush(Color.FromRgb(34, 197, 94)),    // green-500
                    ServerStatus.Warning => new SolidColorBrush(Color.FromRgb(234, 179, 8)),   // yellow-500
                    ServerStatus.Offline => new SolidColorBrush(Color.FromRgb(239, 68, 68)),   // red-500
                    _ => new SolidColorBrush(Color.FromRgb(156, 163, 175))                     // gray-400
                };
            }
            return new SolidColorBrush(Color.FromRgb(156, 163, 175)); // gray-400
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
