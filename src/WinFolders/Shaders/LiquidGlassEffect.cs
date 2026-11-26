using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace WinFolders.Shaders;

/// <summary>
/// GPU HLSL Pixel Shader effect implementing iOS-inspired Liquid Glass:
/// SDF anti-aliased rounded corners, curved-bevel refraction, RGB chromatic dispersion,
/// 9-tap frosted blur, and dual-edge specular rim lighting.
/// </summary>
public sealed class LiquidGlassEffect : ShaderEffect
{
    private static readonly PixelShader SharedShader = new()
    {
        UriSource = new Uri("pack://application:,,,/WinFolders;component/Shaders/LiquidGlass.ps", UriKind.Absolute)
    };

    public static readonly DependencyProperty InputProperty =
        RegisterPixelShaderSamplerProperty(nameof(Input), typeof(LiquidGlassEffect), 0);

    public static readonly DependencyProperty DimensionsProperty =
        DependencyProperty.Register(
            nameof(Dimensions),
            typeof(System.Windows.Media.Media3D.Point4D),
            typeof(LiquidGlassEffect),
            new UIPropertyMetadata(new System.Windows.Media.Media3D.Point4D(220, 220, 28, 0), PixelShaderConstantCallback(0)));

    public static readonly DependencyProperty TintColorProperty =
        DependencyProperty.Register(
            nameof(TintColor),
            typeof(System.Windows.Media.Media3D.Point4D),
            typeof(LiquidGlassEffect),
            new UIPropertyMetadata(new System.Windows.Media.Media3D.Point4D(0.07, 0.07, 0.09, 0.25), PixelShaderConstantCallback(1)));

    public static readonly DependencyProperty OpticalParamsProperty =
        DependencyProperty.Register(
            nameof(OpticalParams),
            typeof(System.Windows.Media.Media3D.Point4D),
            typeof(LiquidGlassEffect),
            new UIPropertyMetadata(new System.Windows.Media.Media3D.Point4D(20.0, 2.4, 2.6, 0.72), PixelShaderConstantCallback(2)));

    public LiquidGlassEffect()
    {
        PixelShader = SharedShader;
        UpdateShaderValue(InputProperty);
        UpdateShaderValue(DimensionsProperty);
        UpdateShaderValue(TintColorProperty);
        UpdateShaderValue(OpticalParamsProperty);
    }

    public System.Windows.Media.Brush Input
    {
        get => (System.Windows.Media.Brush)GetValue(InputProperty);
        set => SetValue(InputProperty, value);
    }

    /// <summary>
    /// (WidthDip, HeightDip, CornerRadiusDip, 0)
    /// </summary>
    public System.Windows.Media.Media3D.Point4D Dimensions
    {
        get => (System.Windows.Media.Media3D.Point4D)GetValue(DimensionsProperty);
        set => SetValue(DimensionsProperty, value);
    }

    /// <summary>
    /// (R 0..1, G 0..1, B 0..1, TintOpacity 0..1)
    /// </summary>
    public System.Windows.Media.Media3D.Point4D TintColor
    {
        get => (System.Windows.Media.Media3D.Point4D)GetValue(TintColorProperty);
        set => SetValue(TintColorProperty, value);
    }

    /// <summary>
    /// (RefractionPx, BlurRadiusPx, DispersionPx, RimStrength)
    /// </summary>
    public System.Windows.Media.Media3D.Point4D OpticalParams
    {
        get => (System.Windows.Media.Media3D.Point4D)GetValue(OpticalParamsProperty);
        set => SetValue(OpticalParamsProperty, value);
    }
}
