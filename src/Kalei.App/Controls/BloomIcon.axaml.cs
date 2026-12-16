using Avalonia;
using Avalonia.Controls;

namespace Kalei.App;

public sealed partial class BloomIcon : UserControl
{
    public static readonly StyledProperty<double> AngleProperty = AvaloniaProperty.Register<BloomIcon, double>(nameof(Angle));

    public BloomIcon() => InitializeComponent();

    /// <summary>Turn of the whole icon in degrees. The Bloom has three equal petals, so a step of 120 looks the same and the turn is seamless.</summary>
    public double Angle
    {
        get => GetValue(AngleProperty);
        set => SetValue(AngleProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == AngleProperty && Stage.RenderTransform is Avalonia.Media.RotateTransform rotor)
        {
            rotor.Angle = Angle;
        }
    }
}
