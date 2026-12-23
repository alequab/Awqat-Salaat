using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AwqatSalaat.WinUI.Controls
{
    /// <summary>
    /// A NumberBox that goes back to the last number when its text is cleared. NumberBox sets Value to NaN then,
    /// which becomes the lowest integer when bound to one, so the Minimum was saved. Bind Number instead of Value.
    /// </summary>
    public class NumberBoxEx : NumberBox
    {
        public static readonly DependencyProperty NumberProperty = DependencyProperty.Register(
            nameof(Number),
            typeof(double),
            typeof(NumberBoxEx),
            new PropertyMetadata(double.NaN, static (d, e) => ((NumberBoxEx)d).Value = (double)e.NewValue));

        public double Number { get => (double)GetValue(NumberProperty); set => SetValue(NumberProperty, value); }

        public NumberBoxEx()
        {
            ValueChanged += (_, _) =>
            {
                if (double.IsNaN(Value))
                {
                    Value = Number;
                }
                else
                {
                    Number = Value;
                }
            };
        }
    }
}
