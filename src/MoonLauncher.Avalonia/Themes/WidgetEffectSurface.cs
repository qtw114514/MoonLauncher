using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using MoonLauncher.ViewModels.Ui.Plugins;
using SkiaSharp;

namespace MoonLauncher.Avalonia.Themes
{
    public sealed class WidgetEffectSurface : Control
    {
        public static readonly StyledProperty<WidgetEffectViewModel> EffectDataProperty =
            AvaloniaProperty.Register<WidgetEffectSurface, WidgetEffectViewModel>(nameof(EffectData));

        public static readonly StyledProperty<CornerRadius> CornerRadiusProperty =
            AvaloniaProperty.Register<WidgetEffectSurface, CornerRadius>(nameof(CornerRadius));

        private WidgetEffectViewModel _subscribed;

        static WidgetEffectSurface()
        {
            AffectsRender<WidgetEffectSurface>(EffectDataProperty, CornerRadiusProperty);
        }

        public WidgetEffectSurface()
        {
            IsHitTestVisible = false;
        }

        public WidgetEffectViewModel EffectData
        {
            get { return GetValue(EffectDataProperty); }
            set { SetValue(EffectDataProperty, value); }
        }

        public CornerRadius CornerRadius
        {
            get { return GetValue(CornerRadiusProperty); }
            set { SetValue(CornerRadiusProperty, value); }
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == EffectDataProperty)
            {
                if (_subscribed != null)
                {
                    _subscribed.PropertyChanged -= OnEffectPropertyChanged;
                    _subscribed = null;
                }

                WidgetEffectViewModel next = change.NewValue as WidgetEffectViewModel;
                if (next != null)
                {
                    _subscribed = next;
                    _subscribed.PropertyChanged += OnEffectPropertyChanged;
                }

                InvalidateVisual();
            }
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            if (_subscribed != null)
            {
                _subscribed.PropertyChanged -= OnEffectPropertyChanged;
                _subscribed = null;
            }
        }

        private void OnEffectPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            WidgetEffectViewModel effect = EffectData;
            Rect bounds = new Rect(Bounds.Size);
            if (effect == null || bounds.Width <= 0 || bounds.Height <= 0)
            {
                return;
            }

            double radius = Math.Max(0, CornerRadius.TopLeft);
            EffectSnapshot snapshot = EffectSnapshot.From(effect, radius);
            context.Custom(new EffectDrawOperation(bounds, snapshot));
        }

        private sealed class EffectSnapshot
        {
            public bool HasBackdrop;
            public float BlurRadius;
            public byte[] NormalMapRgba;
            public int NormalMapWidth;
            public int NormalMapHeight;
            public float DisplaceStrength;
            public float ChromaticOffset;
            public float LightX;
            public float LightY;
            public float SpecularIntensity;
            public float SpecularSharpness;
            public SKColor TintColor;
            public float TintOpacity;
            public float NoiseStrength;
            public float Radius;
            public int Revision;

            public static EffectSnapshot From(WidgetEffectViewModel effect, double radius)
            {
                SKColor tint = SKColors.White;
                if (!string.IsNullOrEmpty(effect.TintColor))
                {
                    SKColor parsed;
                    if (SKColor.TryParse(effect.TintColor, out parsed))
                    {
                        tint = parsed;
                    }
                }

                byte[] copied = null;
                if (effect.HasNormalMap && effect.NormalMapRgba != null)
                {
                    int expected = effect.NormalMapWidth * effect.NormalMapHeight * 4;
                    if (expected > 0 && effect.NormalMapRgba.Length >= expected)
                    {
                        copied = new byte[expected];
                        Buffer.BlockCopy(effect.NormalMapRgba, 0, copied, 0, expected);
                    }
                }

                return new EffectSnapshot
                {
                    HasBackdrop = effect.HasBackdrop,
                    BlurRadius = (float)Math.Max(0, Math.Min(48, effect.BlurRadius)),
                    NormalMapRgba = copied,
                    NormalMapWidth = copied == null ? 0 : effect.NormalMapWidth,
                    NormalMapHeight = copied == null ? 0 : effect.NormalMapHeight,
                    DisplaceStrength = (float)Math.Max(0, Math.Min(64, effect.DisplaceStrength)),
                    ChromaticOffset = (float)Math.Max(0, Math.Min(8, effect.ChromaticOffset)),
                    LightX = (float)effect.LightX,
                    LightY = (float)effect.LightY,
                    SpecularIntensity = (float)Math.Max(0, Math.Min(2, effect.SpecularIntensity)),
                    SpecularSharpness = (float)Math.Max(0.5, Math.Min(16, effect.SpecularSharpness)),
                    TintColor = tint,
                    TintOpacity = (float)Math.Max(0, Math.Min(1, effect.TintOpacity)),
                    NoiseStrength = (float)Math.Max(0, Math.Min(0.5, effect.NoiseStrength)),
                    Radius = (float)radius,
                    Revision = effect.Revision,
                };
            }
        }

        private sealed class EffectDrawOperation : ICustomDrawOperation
        {
            private const string GlassShaderSource = @"
uniform float2 uSize;
uniform float uRadius;
uniform float uDisplace;
uniform float uChromatic;
uniform float2 uLightDir;
uniform float uSpecular;
uniform float uSharpness;
uniform float4 uTint;
uniform float uTintOpacity;
uniform float uNoise;
uniform float uHasNormal;
uniform shader uNormal;

float hash21(float2 p) {
    p = fract(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return fract(p.x * p.y);
}

half4 main(float2 fragCoord) {
    float2 uv = clamp(fragCoord / max(uSize, float2(1.0)), 0.0, 1.0);
    float2 centered = (fragCoord - 0.5 * uSize) / max(min(uSize.x, uSize.y), 1.0);
    float2 edgeDist = min(fragCoord, uSize - fragCoord);
    float minEdge = min(edgeDist.x, edgeDist.y);
    float bevel = 1.0 - smoothstep(0.0, max(uRadius * 1.15, 14.0), minEdge);

    float2 normal = float2(0.0, 0.0);
    float normalZ = 1.0;
    if (uHasNormal > 0.5) {
        half4 nSample = uNormal.eval(uv);
        normal = float2(nSample.r * 2.0 - 1.0, nSample.g * 2.0 - 1.0);
        normalZ = max(float(nSample.b) * 2.0 - 1.0, 0.05);
    } else {
        float2 corner = max(abs(fragCoord - 0.5 * uSize) - (0.5 * uSize - uRadius), float2(0.0));
        float2 sgn = sign(fragCoord - 0.5 * uSize);
        float len = max(length(corner), 0.001);
        normal = sgn * (corner / len) * bevel;
        normalZ = sqrt(max(1.0 - dot(normal, normal), 0.05));
    }

    float2 lightN = normalize(float2(uLightDir.x - 0.5, uLightDir.y - 0.5) + float2(0.001, 0.001));
    float3 N = normalize(float3(normal * 0.9, normalZ));
    float3 L = normalize(float3(-lightN.x, -lightN.y, 0.72));
    float3 V = float3(0.0, 0.0, 1.0);
    float3 H = normalize(L + V);

    float fresnel = pow(max(1.0 - dot(N, V), 0.0), max(uSharpness * 0.65, 1.0));
    float ndh = pow(max(dot(N, H), 0.0), max(uSharpness * 4.0, 4.0));
    float rimLight = clamp(max(fresnel * bevel * 0.9, ndh * 0.85) * uSpecular, 0.0, 1.0);

    float refractWave = dot(normal, lightN) * (uDisplace / 48.0);
    float chromaSpread = (uChromatic / 8.0) * bevel * 0.22;
    float3 refractCol = float3(
        clamp(0.92 + refractWave + chromaSpread, 0.0, 1.0),
        clamp(0.95 + refractWave * 0.6, 0.0, 1.0),
        clamp(0.99 + refractWave - chromaSpread, 0.0, 1.0)
    );

    float3 baseTint = mix(refractCol, uTint.rgb, clamp(uTintOpacity, 0.0, 1.0));
    float grain = (hash21(fragCoord) - 0.5) * uNoise;
    float3 rgb = clamp(baseTint + float3(rimLight) + float3(grain), 0.0, 1.0);

    float alpha = clamp(uTintOpacity * 0.62 + rimLight * 0.55 + bevel * (uDisplace / 64.0) * 0.16 + abs(grain) * 0.4, 0.0, 0.88);
    float sheen = clamp(0.18 * (1.0 - uv.y) * (1.0 - length(centered) * 0.55) * uSpecular, 0.0, 0.24);
    rgb = clamp(rgb + float3(sheen), 0.0, 1.0);
    alpha = clamp(alpha + sheen * 0.5, 0.0, 0.9);
    return half4(rgb * alpha, alpha);
}
";

            private static readonly SKRuntimeEffect CompiledEffect;
            private readonly Rect _bounds;
            private readonly EffectSnapshot _snapshot;

            static EffectDrawOperation()
            {
                string errors;
                CompiledEffect = SKRuntimeEffect.Create(GlassShaderSource, out errors);
            }

            public EffectDrawOperation(Rect bounds, EffectSnapshot snapshot)
            {
                _bounds = bounds;
                _snapshot = snapshot;
            }

            public Rect Bounds
            {
                get { return _bounds; }
            }

            public void Dispose()
            {
            }

            public bool Equals(ICustomDrawOperation other)
            {
                EffectDrawOperation op = other as EffectDrawOperation;
                if (op == null)
                {
                    return false;
                }

                return op._bounds == _bounds && op._snapshot.Revision == _snapshot.Revision;
            }

            public bool HitTest(Point p)
            {
                return false;
            }

            public void Render(ImmediateDrawingContext context)
            {
                ISkiaSharpApiLeaseFeature leaseFeature = context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature)) as ISkiaSharpApiLeaseFeature;
                if (leaseFeature == null)
                {
                    return;
                }

                using (ISkiaSharpApiLease lease = leaseFeature.Lease())
                {
                    SKCanvas canvas = lease.SkCanvas;
                    if (canvas == null)
                    {
                        return;
                    }

                    SKRect rect = SKRect.Create(
                        (float)_bounds.X,
                        (float)_bounds.Y,
                        (float)_bounds.Width,
                        (float)_bounds.Height);

                    using (SKRoundRect rrect = new SKRoundRect(rect, _snapshot.Radius))
                    {
                        int saveCount = canvas.Save();
                        canvas.ClipRoundRect(rrect, SKClipOperation.Intersect, true);

                        if (_snapshot.HasBackdrop && _snapshot.BlurRadius > 0.1f)
                        {
                            using (SKImageFilter blur = SKImageFilter.CreateBlur(_snapshot.BlurRadius * 0.5f, _snapshot.BlurRadius * 0.5f))
                            using (SKPaint backdropPaint = new SKPaint
                            {
                                IsAntialias = true,
                                ImageFilter = blur,
                                Color = new SKColor(255, 255, 255, 28),
                            })
                            {
                                canvas.DrawRoundRect(rrect, backdropPaint);
                            }
                        }

                        if (!RenderWithRuntimeEffect(canvas, rect))
                        {
                            RenderFallback(canvas, rrect);
                        }

                        canvas.RestoreToCount(saveCount);

                        if (_snapshot.SpecularIntensity > 0.01f)
                        {
                            float rimAlpha = (byte)Math.Max(0, Math.Min(255, (int)(_snapshot.SpecularIntensity * 140f)));
                            using (SKShader rimShader = SKShader.CreateLinearGradient(
                                new SKPoint(rect.Left, rect.Top),
                                new SKPoint(rect.Right, rect.Bottom),
                                new[]
                                {
                                    new SKColor(255, 255, 255, (byte)rimAlpha),
                                    new SKColor(255, 255, 255, (byte)(rimAlpha / 4)),
                                    new SKColor(255, 255, 255, (byte)(rimAlpha / 2)),
                                },
                                new[] { 0f, 0.5f, 1f },
                                SKShaderTileMode.Clamp))
                            using (SKPaint borderPaint = new SKPaint
                            {
                                IsAntialias = true,
                                Style = SKPaintStyle.Stroke,
                                StrokeWidth = 1.25f,
                                Shader = rimShader,
                            })
                            {
                                SKRect inset = rect;
                                inset.Inflate(-0.625f, -0.625f);
                                using (SKRoundRect inner = new SKRoundRect(inset, Math.Max(0f, _snapshot.Radius - 0.625f)))
                                {
                                    canvas.DrawRoundRect(inner, borderPaint);
                                }
                            }
                        }
                    }
                }
            }

            private bool RenderWithRuntimeEffect(SKCanvas canvas, SKRect rect)
            {
                if (CompiledEffect == null)
                {
                    return false;
                }

                SKImage normalImage = null;
                SKShader normalShader = null;
                try
                {
                    bool hasNormal = false;
                    if (_snapshot.NormalMapRgba != null && _snapshot.NormalMapWidth > 0 && _snapshot.NormalMapHeight > 0)
                    {
                        using (SKData data = SKData.CreateCopy(_snapshot.NormalMapRgba))
                        {
                            SKImageInfo info = new SKImageInfo(
                                _snapshot.NormalMapWidth,
                                _snapshot.NormalMapHeight,
                                SKColorType.Rgba8888,
                                SKAlphaType.Unpremul);
                            normalImage = SKImage.FromPixels(info, data, _snapshot.NormalMapWidth * 4);
                        }

                        if (normalImage != null)
                        {
                            SKMatrix scale = SKMatrix.CreateScale(
                                1f / _snapshot.NormalMapWidth,
                                1f / _snapshot.NormalMapHeight);
                            normalShader = normalImage.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, scale);
                            hasNormal = normalShader != null;
                        }
                    }

                    if (normalShader == null)
                    {
                        normalShader = SKShader.CreateColor(new SKColor(128, 128, 255, 255));
                    }

                    var uniforms = new SKRuntimeEffectUniforms(CompiledEffect);
                    uniforms["uSize"] = new[] { rect.Width, rect.Height };
                    uniforms["uRadius"] = _snapshot.Radius;
                    uniforms["uDisplace"] = _snapshot.DisplaceStrength;
                    uniforms["uChromatic"] = _snapshot.ChromaticOffset;
                    uniforms["uLightDir"] = new[] { _snapshot.LightX, _snapshot.LightY };
                    uniforms["uSpecular"] = _snapshot.SpecularIntensity;
                    uniforms["uSharpness"] = _snapshot.SpecularSharpness;
                    uniforms["uTint"] = new[]
                    {
                        _snapshot.TintColor.Red / 255f,
                        _snapshot.TintColor.Green / 255f,
                        _snapshot.TintColor.Blue / 255f,
                        _snapshot.TintColor.Alpha / 255f,
                    };
                    uniforms["uTintOpacity"] = _snapshot.TintOpacity;
                    uniforms["uNoise"] = _snapshot.NoiseStrength;
                    uniforms["uHasNormal"] = hasNormal ? 1f : 0f;

                    var children = new SKRuntimeEffectChildren(CompiledEffect);
                    children["uNormal"] = normalShader;

                    using (SKShader shader = CompiledEffect.ToShader(true, uniforms, children))
                    using (SKPaint paint = new SKPaint { IsAntialias = true, Shader = shader })
                    {
                        if (shader == null)
                        {
                            return false;
                        }

                        canvas.DrawRect(rect, paint);
                        return true;
                    }
                }
                finally
                {
                    if (normalShader != null)
                    {
                        normalShader.Dispose();
                    }

                    if (normalImage != null)
                    {
                        normalImage.Dispose();
                    }
                }
            }

            private void RenderFallback(SKCanvas canvas, SKRoundRect rrect)
            {
                byte alpha = (byte)Math.Max(0, Math.Min(255, (int)(_snapshot.TintOpacity * 255f)));
                SKColor fill = _snapshot.TintColor.WithAlpha(alpha);
                using (SKPaint paint = new SKPaint { IsAntialias = true, Color = fill })
                {
                    canvas.DrawRoundRect(rrect, paint);
                }
            }
        }
    }
}
