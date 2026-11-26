// iOS 26 / AndroidLiquidGlass-inspired optical Liquid Glass Pixel Shader (ps_3_0 for WPF ShaderEffect)
// Features:
//  - Isotropic Rounded-Rect Signed Distance Field (SDF) with subpixel anti-aliasing
//  - Curved glass bevel refraction (physical lens edge distortion)
//  - RGB chromatic dispersion along the curved rim
//  - 9-tap frosted glass blur
//  - Dual-edge specular rim highlights (top-left bright key + bottom-right soft fill)
//  - User-controlled tint color & transparency

sampler2D input : register(s0);

// c0: (widthDip, heightDip, cornerRadiusDip, paddingFactor)
float4 Dimensions : register(c0);

// c1: (r, g, b, tintOpacity 0..1)
float4 TintColor : register(c1);

// c2: (refractionStrength, blurRadiusPx, dispersionPx, rimStrength)
float4 OpticalParams : register(c2);

float sdRoundedBox(float2 p, float2 b, float r)
{
    float2 q = abs(p) - b + r;
    return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r;
}

float2 calcNormal(float2 p, float2 b, float r)
{
    const float eps = 0.75;
    float dx = sdRoundedBox(p + float2(eps, 0.0), b, r) - sdRoundedBox(p - float2(eps, 0.0), b, r);
    float dy = sdRoundedBox(p + float2(0.0, eps), b, r) - sdRoundedBox(p - float2(0.0, eps), b, r);
    float2 g = float2(dx, dy);
    float len = max(length(g), 0.0001);
    return g / len;
}

float3 sampleBlurred(float2 uv, float2 texelStep)
{
    // Fast 9-tap Gaussian-weighted blur centered at refracted UV
    float3 c = tex2D(input, saturate(uv)).rgb * 0.24;

    c += tex2D(input, saturate(uv + float2( texelStep.x,  0.0))).rgb * 0.11;
    c += tex2D(input, saturate(uv + float2(-texelStep.x,  0.0))).rgb * 0.11;
    c += tex2D(input, saturate(uv + float2( 0.0,  texelStep.y))).rgb * 0.11;
    c += tex2D(input, saturate(uv + float2( 0.0, -texelStep.y))).rgb * 0.11;

    float2 d = texelStep * 0.78;
    c += tex2D(input, saturate(uv + float2( d.x,  d.y))).rgb * 0.08;
    c += tex2D(input, saturate(uv + float2(-d.x,  d.y))).rgb * 0.08;
    c += tex2D(input, saturate(uv + float2( d.x, -d.y))).rgb * 0.08;
    c += tex2D(input, saturate(uv + float2(-d.x, -d.y))).rgb * 0.08;

    return c;
}

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 size = max(Dimensions.xy, float2(1.0, 1.0));
    float2 halfSize = size * 0.5;
    float radius = min(Dimensions.z, min(halfSize.x, halfSize.y));

    float2 p = (uv - 0.5) * size;
    float dist = sdRoundedBox(p, halfSize, radius);

    // Smooth subpixel anti-aliased rounded rectangle mask (zero sharp corners, zero staircase)
    float alphaMask = saturate(0.5 - dist * 0.85);
    if (alphaMask <= 0.001)
    {
        return float4(0.0, 0.0, 0.0, 0.0);
    }

    float edgeDepth = max(0.0, -dist);
    float2 normal = calcNormal(p, halfSize, radius);

    // Curved meniscus bevel thickness (scales gracefully with folder size)
    float bevelWidth = clamp(min(halfSize.x, halfSize.y) * 0.30, 16.0, 38.0);
    float t = saturate(edgeDepth / bevelWidth);

    // Optical lens slope: steepest right at the glass rim, smoothly flat toward the center
    float lensCurve = (1.0 - t);
    float slope = lensCurve * lensCurve * (1.5 - 0.5 * lensCurve);

    // Map interior UVs with safe margin into captured backdrop
    float refractPx = OpticalParams.x * slope;
    float2 refractUv = uv - (normal * refractPx) / size;

    // Subtle frosted blur
    float2 blurStep = float2(OpticalParams.y, OpticalParams.y) / size;
    float3 refracted = sampleBlurred(refractUv, blurStep);

    // Chromatic dispersion (prismatic R/B offset along the curved bevel edge)
    float dispPx = OpticalParams.z * slope;
    float2 dispUv = (normal * dispPx) / size;
    float rCh = tex2D(input, saturate(refractUv + dispUv)).r;
    float bCh = tex2D(input, saturate(refractUv - dispUv)).b;
    float dispMix = saturate(slope * 0.85);
    float3 glassRgb = float3(
        lerp(refracted.r, rCh, dispMix),
        refracted.g,
        lerp(refracted.b, bCh, dispMix)
    );

    // Slight vibrance/brightness lift inside glass (classic Apple optical vibrancy)
    glassRgb = saturate(glassRgb * 1.06 + 0.012);

    // Blend user's chosen tint color & opacity (0% transparency = solid, 100% = pure crystal lens)
    float tintAlpha = saturate(TintColor.a);
    float3 tinted = lerp(glassRgb, TintColor.rgb, tintAlpha);

    // Dual-edge specular rim highlights (top-left bright key light + bottom-right subtle bounce)
    float rimThin = exp(-edgeDepth * 0.58);
    float innerGlow = exp(-edgeDepth * 0.14) * (1.0 - t);

    float2 keyDir = normalize(float2(-0.72, -0.82));
    float keySpec = pow(saturate(dot(normal, keyDir)), 2.2);
    float fillSpec = pow(saturate(dot(normal, -keyDir)), 2.8) * 0.45;
    float omniRim = 0.20;

    float rimStrength = OpticalParams.w;
    float specular = (rimThin * (omniRim + keySpec * 0.95 + fillSpec) + innerGlow * (0.06 + keySpec * 0.12)) * rimStrength;

    // Reduce harsh white glare slightly if user chose pure solid 0% transparency on light theme
    float3 finalRgb = saturate(tinted + specular);

    // WPF expects premultiplied alpha output from Pixel Shaders
    return float4(finalRgb * alphaMask, alphaMask);
}
