using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using SharpDX;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using Buffer = SharpDX.Direct3D11.Buffer;
using Device = SharpDX.Direct3D11.Device;

namespace SlNativeTest
{
    // Draws with SharpDX 2.6.3 (managed D3D11) into the surface texture that the native content provider owns:
    //   - a coloured triangle, to prove managed D3D11 on the native device works;
    //   - a quad textured with a bitmap drawn by native Direct2D + DirectWrite on the SAME device, to prove the hybrid.
    internal sealed class HybridRenderer
    {
        private const int Stride = 32;      // float2 position, float2 uv, float4 colour
        private const int D2DWidth = 512;
        private const int D2DHeight = 256;

        private VertexShader _vertexShader;
        private PixelShader _pixelShader;
        private InputLayout _layout;
        private Buffer _triangle;
        private Buffer _quad;
        private SamplerState _sampler;
        private RasterizerState _rasterizer;
        private Texture2D _white;
        private ShaderResourceView _whiteView;
        private Texture2D _d2dTexture;
        private ShaderResourceView _d2dView;
        private string _nativeResult = "native Direct2D not run yet";
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private int _frames;
        private string _error;
        private string _status = "waiting for the first frame";

        public string Status
        {
            get { return _error != null ? "ERROR " + _error : _status; }
        }

        // Called on the render thread. The three pointers carry one reference each, which the wrappers below release.
        public void OnFrame(long devicePtr, long contextPtr, long rtvPtr, int width, int height)
        {
            Device device = null;
            DeviceContext context = null;
            RenderTargetView rtv = null;
            if (_frames == 0)
            {
                _status = "first callback reached managed code";
            }

            try
            {
                device = new Device(new IntPtr(devicePtr));
                context = new DeviceContext(new IntPtr(contextPtr));
                rtv = new RenderTargetView(new IntPtr(rtvPtr));

                if (_vertexShader == null)
                {
                    CreateResources(device);
                }

                context.OutputMerger.SetTargets(rtv);
                context.Rasterizer.SetViewport(new ViewportF(0, 0, width, height, 0.0f, 1.0f));
                context.Rasterizer.State = _rasterizer;
                context.ClearRenderTargetView(rtv, new Color4(0.39f, 0.58f, 0.93f, 1.0f));

                context.InputAssembler.InputLayout = _layout;
                context.InputAssembler.PrimitiveTopology = PrimitiveTopology.TriangleList;
                context.VertexShader.Set(_vertexShader);
                context.PixelShader.Set(_pixelShader);
                context.PixelShader.SetSampler(0, _sampler);

                context.InputAssembler.SetVertexBuffers(0, new VertexBufferBinding(_triangle, Stride, 0));
                context.PixelShader.SetShaderResource(0, _whiteView);
                context.Draw(3, 0);

                context.InputAssembler.SetVertexBuffers(0, new VertexBufferBinding(_quad, Stride, 0));
                context.PixelShader.SetShaderResource(0, _d2dView);
                context.Draw(6, 0);

                _frames++;
                if (_frames == 1 || _frames % 30 == 0)
                {
                    _status = string.Format("OK, frame {0}, {1:0.0} fps\nmanaged: SharpDX 2.6.3 D3D11\n{2}", _frames, _frames * 1000.0 / _clock.ElapsedMilliseconds, _nativeResult);
                }
            }
            catch (Exception ex)
            {
                _error = ex.GetType().Name + ": " + ex.Message;
            }
            finally
            {
                if (rtv != null) rtv.Dispose();
                if (context != null) context.Dispose();
                if (device != null) device.Dispose();
            }
        }

        private void CreateResources(Device device)
        {
            _vertexShader = new VertexShader(device, HybridShaders.VertexShader);
            _pixelShader = new PixelShader(device, HybridShaders.PixelShader);
            _layout = new InputLayout(device, HybridShaders.VertexShader, new[]
            {
                new InputElement("POSITION", 0, Format.R32G32_Float, 0, 0),
                new InputElement("TEXCOORD", 0, Format.R32G32_Float, 8, 0),
                new InputElement("COLOR", 0, Format.R32G32B32A32_Float, 16, 0)
            });

            // Clockwise triangles (the default front face); culling is off anyway.
            _triangle = Buffer.Create(device, BindFlags.VertexBuffer, new float[]
            {
                 0.0f,  0.95f, 0.5f, 0.5f, 1.0f, 0.2f, 0.2f, 1.0f,
                 0.8f,  0.10f, 0.5f, 0.5f, 0.2f, 1.0f, 0.2f, 1.0f,
                -0.8f,  0.10f, 0.5f, 0.5f, 0.2f, 0.4f, 1.0f, 1.0f
            });
            _quad = Buffer.Create(device, BindFlags.VertexBuffer, new float[]
            {
                -0.95f,  0.0f,  0.0f, 0.0f, 1, 1, 1, 1,
                 0.95f,  0.0f,  1.0f, 0.0f, 1, 1, 1, 1,
                 0.95f, -0.95f, 1.0f, 1.0f, 1, 1, 1, 1,
                -0.95f,  0.0f,  0.0f, 0.0f, 1, 1, 1, 1,
                 0.95f, -0.95f, 1.0f, 1.0f, 1, 1, 1, 1,
                -0.95f, -0.95f, 0.0f, 1.0f, 1, 1, 1, 1
            });

            // Feature level 9_x wants MaxLOD = float.MaxValue and depth clip enabled.
            _sampler = new SamplerState(device, new SamplerStateDescription
            {
                Filter = Filter.MinMagMipLinear,
                AddressU = TextureAddressMode.Clamp,
                AddressV = TextureAddressMode.Clamp,
                AddressW = TextureAddressMode.Clamp,
                ComparisonFunction = Comparison.Never,
                MinimumLod = 0,
                MaximumLod = float.MaxValue
            });
            _rasterizer = new RasterizerState(device, new RasterizerStateDescription
            {
                CullMode = CullMode.None,
                FillMode = FillMode.Solid,
                IsDepthClipEnabled = true
            });

            var whiteDesc = new Texture2DDescription
            {
                Width = 1,
                Height = 1,
                MipLevels = 1,
                ArraySize = 1,
                Format = Format.B8G8R8A8_UNorm,
                SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Immutable,
                BindFlags = BindFlags.ShaderResource
            };
            using (var pixel = DataStream.Create(new uint[] { 0xFFFFFFFF }, true, false))
            {
                _white = new Texture2D(device, whiteDesc, new DataRectangle(pixel.DataPointer, 4));
            }

            _whiteView = new ShaderResourceView(device, _white);

            _d2dTexture = new Texture2D(device, new Texture2DDescription
            {
                Width = D2DWidth,
                Height = D2DHeight,
                MipLevels = 1,
                ArraySize = 1,
                Format = Format.B8G8R8A8_UNorm,
                SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource
            });
            _d2dView = new ShaderResourceView(device, _d2dTexture);

            // Native Direct2D + DirectWrite draw into the texture SharpDX just created, on the same device.
            // "Priliš žluťoučký kůň" spelled with escapes.
            _nativeResult = ProbeHybrid.TextureDrawer.DrawText(device.NativePointer.ToInt64(), _d2dTexture.NativePointer.ToInt64(),
                "Příliš žluťoučký kůň (Direct2D)");
        }
    }
}
