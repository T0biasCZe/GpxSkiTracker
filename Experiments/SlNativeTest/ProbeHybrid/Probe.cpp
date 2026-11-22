#include "pch.h"
#include "Probe.h"
#include <wrl/module.h>
#include <Windows.Phone.Graphics.Interop.h>
#include <DrawingSurfaceNative.h>
#include <d3d11_1.h>
#include <d2d1_1.h>
#include <dwrite_1.h>

#pragma comment(lib, "d3d11.lib")
#pragma comment(lib, "dxgi.lib")
#pragma comment(lib, "d2d1.lib")
#pragma comment(lib, "dwrite.lib")

using namespace Microsoft::WRL;

namespace ProbeHybrid
{
    class HybridProvider : public RuntimeClass<
        RuntimeClassFlags<WinRtClassicComMix>,
        ABI::Windows::Phone::Graphics::Interop::IDrawingSurfaceContentProvider,
        IDrawingSurfaceContentProviderNative>
    {
    public:
        void Configure(int width, int height, FrameCallback^ callback)
        {
            m_width = width;
            m_height = height;
            m_callback = callback;
        }

        // IDrawingSurfaceContentProviderNative
        HRESULT STDMETHODCALLTYPE Connect(_In_ IDrawingSurfaceRuntimeHostNative* host)
        {
            m_host = host;
            m_connects++;
            D3D_FEATURE_LEVEL levels[] = { D3D_FEATURE_LEVEL_9_3, D3D_FEATURE_LEVEL_9_1 };
            D3D_FEATURE_LEVEL got;
            m_connectHr = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                levels, 2, D3D11_SDK_VERSION, &m_device, &got, &m_context);
            return m_connectHr;
        }

        // What the render thread has done so far; read by the UI thread for the status line.
        Platform::String^ Diagnostics()
        {
            wchar_t line[400];
            swprintf_s(line, L"native: connect %d (hr 0x%08X), prepare %d, getTexture %d (last hr 0x%08X), size %dx%d (surface %.0fx%.0f),\ncallback entered %d / returned %d, disconnect %d",
                m_connects, (unsigned)m_connectHr, m_prepares, m_getTextures, (unsigned)m_lastHr, m_width, m_height, m_surfaceWidth, m_surfaceHeight,
                m_callbacksEntered, m_callbacksReturned, m_disconnects);
            return ref new Platform::String(line);
        }

        void STDMETHODCALLTYPE Disconnect()
        {
            m_disconnects++;
            m_sync = nullptr;
            m_rtv = nullptr;
            m_texture = nullptr;
            m_context = nullptr;
            m_device = nullptr;
            m_host = nullptr;
        }

        HRESULT STDMETHODCALLTYPE PrepareResources(_In_ const LARGE_INTEGER*, _Out_ BOOL* contentDirty)
        {
            m_prepares++;
            *contentDirty = TRUE;
            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE GetTexture(_In_ const DrawingSurfaceSizeF* size, _Out_ IDrawingSurfaceSynchronizedTextureNative** synchronizedTexture,
            _Out_ DrawingSurfaceRectF* textureSubRectangle)
        {
            m_getTextures++;
            m_surfaceWidth = size->width;
            m_surfaceHeight = size->height;
            m_lastHr = GetTextureCore(size, synchronizedTexture, textureSubRectangle);
            return m_lastHr;
        }

    private:
        HRESULT GetTextureCore(const DrawingSurfaceSizeF* size, IDrawingSurfaceSynchronizedTextureNative** synchronizedTexture,
            DrawingSurfaceRectF* textureSubRectangle)
        {
            if (!m_device || !m_host)
            {
                return E_FAIL;
            }

            if (!m_sync)
            {
                // The page may have measured the surface before layout (0 x 0); then use the size the host asks for.
                if (m_width <= 0 || m_height <= 0)
                {
                    m_width = static_cast<int>(size->width);
                    m_height = static_cast<int>(size->height);
                }

                D3D11_TEXTURE2D_DESC desc = {};
                desc.Width = m_width;
                desc.Height = m_height;
                desc.MipLevels = 1;
                desc.ArraySize = 1;
                desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
                desc.SampleDesc.Count = 1;
                desc.Usage = D3D11_USAGE_DEFAULT;
                desc.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE;
                // The compositor opens the texture from its own device: CreateSynchronizedTexture rejects it (E_INVALIDARG) unless shared.
                desc.MiscFlags = D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX | D3D11_RESOURCE_MISC_SHARED_NTHANDLE;
                HRESULT hr = m_device->CreateTexture2D(&desc, nullptr, &m_texture);
                if (SUCCEEDED(hr))
                {
                    hr = m_device->CreateRenderTargetView(m_texture.Get(), nullptr, &m_rtv);
                }

                if (SUCCEEDED(hr))
                {
                    hr = m_host->CreateSynchronizedTexture(m_texture.Get(), &m_sync);
                }

                if (FAILED(hr))
                {
                    return hr;
                }
            }

            textureSubRectangle->left = 0.0f;
            textureSubRectangle->top = 0.0f;
            textureSubRectangle->right = static_cast<FLOAT>(m_width);
            textureSubRectangle->bottom = static_cast<FLOAT>(m_height);
            *synchronizedTexture = nullptr;
            HRESULT hr = m_sync.CopyTo(synchronizedTexture);
            if (SUCCEEDED(hr))
            {
                hr = m_sync->BeginDraw();
                if (SUCCEEDED(hr))
                {
                    if (m_callback != nullptr)
                    {
                        // The managed side owns these references and disposes them.
                        m_device.Get()->AddRef();
                        m_context.Get()->AddRef();
                        m_rtv.Get()->AddRef();
                        m_callbacksEntered++;
                        try
                        {
                            m_callback(reinterpret_cast<int64>(m_device.Get()), reinterpret_cast<int64>(m_context.Get()),
                                reinterpret_cast<int64>(m_rtv.Get()), m_width, m_height);
                        }
                        catch (Platform::Exception^)
                        {
                        }

                        m_callbacksReturned++;
                    }

                    m_host->RequestAdditionalFrame();
                    m_sync->EndDraw();
                }
            }

            return hr;
        }

        int m_width = 0;
        int m_height = 0;
        volatile int m_connects = 0;
        volatile int m_disconnects = 0;
        volatile int m_prepares = 0;
        volatile int m_getTextures = 0;
        volatile int m_callbacksEntered = 0;
        volatile int m_callbacksReturned = 0;
        volatile HRESULT m_connectHr = S_OK;
        volatile HRESULT m_lastHr = S_OK;
        float m_surfaceWidth = 0;
        float m_surfaceHeight = 0;
        FrameCallback^ m_callback;
        ComPtr<IDrawingSurfaceRuntimeHostNative> m_host;
        ComPtr<IDrawingSurfaceSynchronizedTextureNative> m_sync;
        ComPtr<ID3D11Device> m_device;
        ComPtr<ID3D11DeviceContext> m_context;
        ComPtr<ID3D11Texture2D> m_texture;
        ComPtr<ID3D11RenderTargetView> m_rtv;
    };

    HybridHost::HybridHost()
    {
        RenderWidth = 480;
        RenderHeight = 800;
    }

    Windows::Phone::Graphics::Interop::IDrawingSurfaceContentProvider^ HybridHost::CreateContentProvider()
    {
        if (m_provider == nullptr)
        {
            m_provider = Make<HybridProvider>();
        }

        m_provider->Configure(RenderWidth, RenderHeight, Callback);
        return reinterpret_cast<Windows::Phone::Graphics::Interop::IDrawingSurfaceContentProvider^>(m_provider.Get());
    }

    Platform::String^ HybridHost::Diagnostics()
    {
        return m_provider == nullptr ? L"native: no content provider yet" : m_provider->Diagnostics();
    }

    static void AddStep(std::wstring& out, const wchar_t* what, HRESULT hr)
    {
        wchar_t line[256];
        swprintf_s(line, L"%s: %s (0x%08X)\n", what, SUCCEEDED(hr) ? L"OK" : L"FAIL", (unsigned)hr);
        out += line;
    }

    // Same recipe as the ProbeD2D test, but on a device and a texture that belong to somebody else (the managed SharpDX side).
    Platform::String^ TextureDrawer::DrawText(int64 devicePtr, int64 texturePtr, Platform::String^ text)
    {
        std::wstring out;
        ID3D11Device* device = reinterpret_cast<ID3D11Device*>(devicePtr);
        ID3D11Texture2D* texture = reinterpret_cast<ID3D11Texture2D*>(texturePtr);

        D2D1_FACTORY_OPTIONS options = {};
        ComPtr<ID2D1Factory1> factory;
        HRESULT hr = D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, __uuidof(ID2D1Factory1), &options, reinterpret_cast<void**>(factory.GetAddressOf()));
        AddStep(out, L"D2D1CreateFactory", hr);
        if (FAILED(hr)) { return ref new Platform::String(out.c_str()); }

        ComPtr<IDXGIDevice> dxgiDevice;
        hr = device->QueryInterface(IID_PPV_ARGS(&dxgiDevice));
        AddStep(out, L"QueryInterface(IDXGIDevice) on the managed device", hr);
        if (FAILED(hr)) { return ref new Platform::String(out.c_str()); }

        ComPtr<ID2D1Device> d2dDevice;
        hr = factory->CreateDevice(dxgiDevice.Get(), &d2dDevice);
        AddStep(out, L"ID2D1Factory1::CreateDevice", hr);
        if (FAILED(hr)) { return ref new Platform::String(out.c_str()); }

        ComPtr<ID2D1DeviceContext> d2d;
        hr = d2dDevice->CreateDeviceContext(D2D1_DEVICE_CONTEXT_OPTIONS_NONE, &d2d);
        AddStep(out, L"CreateDeviceContext", hr);
        if (FAILED(hr)) { return ref new Platform::String(out.c_str()); }

        ComPtr<IDXGISurface> surface;
        hr = texture->QueryInterface(IID_PPV_ARGS(&surface));
        AddStep(out, L"QueryInterface(IDXGISurface) on the managed texture", hr);
        if (FAILED(hr)) { return ref new Platform::String(out.c_str()); }

        D2D1_BITMAP_PROPERTIES1 props = D2D1::BitmapProperties1(D2D1_BITMAP_OPTIONS_TARGET | D2D1_BITMAP_OPTIONS_CANNOT_DRAW,
            D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED));
        ComPtr<ID2D1Bitmap1> bitmap;
        hr = d2d->CreateBitmapFromDxgiSurface(surface.Get(), &props, &bitmap);
        AddStep(out, L"CreateBitmapFromDxgiSurface", hr);
        if (FAILED(hr)) { return ref new Platform::String(out.c_str()); }
        d2d->SetTarget(bitmap.Get());

        ComPtr<IDWriteFactory> dwrite;
        ComPtr<IDWriteTextFormat> format;
        hr = DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory), reinterpret_cast<IUnknown**>(dwrite.GetAddressOf()));
        if (SUCCEEDED(hr))
        {
            hr = dwrite->CreateTextFormat(L"Segoe WP", nullptr, DWRITE_FONT_WEIGHT_BOLD, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL, 26.0f, L"cs-cz", &format);
        }

        AddStep(out, L"DirectWrite text format", hr);

        D2D1_SIZE_F size = bitmap->GetSize();
        ComPtr<ID2D1SolidColorBrush> white, orange;
        d2d->CreateSolidColorBrush(D2D1::ColorF(1, 1, 1, 1), &white);
        d2d->CreateSolidColorBrush(D2D1::ColorF(1.0f, 0.55f, 0.1f, 1), &orange);

        ComPtr<ID2D1PathGeometry> path;
        factory->CreatePathGeometry(&path);
        ComPtr<ID2D1GeometrySink> sink;
        path->Open(&sink);
        sink->BeginFigure(D2D1::Point2F(10, size.height - 20), D2D1_FIGURE_BEGIN_HOLLOW);
        sink->AddLine(D2D1::Point2F(size.width * 0.3f, size.height * 0.5f));
        sink->AddLine(D2D1::Point2F(size.width * 0.6f, size.height * 0.8f));
        sink->AddLine(D2D1::Point2F(size.width - 10, size.height * 0.3f));
        sink->EndFigure(D2D1_FIGURE_END_OPEN);
        sink->Close();

        D2D1_STROKE_STYLE_PROPERTIES1 strokeProps = D2D1::StrokeStyleProperties1(D2D1_CAP_STYLE_ROUND, D2D1_CAP_STYLE_ROUND, D2D1_CAP_STYLE_ROUND,
            D2D1_LINE_JOIN_ROUND, 10.0f, D2D1_DASH_STYLE_CUSTOM, 0.0f);
        float dashes[] = { 2.0f, 2.0f };
        ComPtr<ID2D1StrokeStyle1> stroke;
        factory->CreateStrokeStyle(strokeProps, dashes, 2, &stroke);

        d2d->BeginDraw();
        d2d->Clear(D2D1::ColorF(0.05f, 0.15f, 0.35f, 1.0f));
        d2d->DrawGeometry(path.Get(), orange.Get(), 8.0f, stroke.Get());
        if (format)
        {
            d2d->DrawText(text->Data(), text->Length(), format.Get(), D2D1::RectF(8, 8, size.width - 8, 80), white.Get());
        }

        AddStep(out, L"EndDraw", d2d->EndDraw());
        return ref new Platform::String(out.c_str());
    }
}
