#include "pch.h"
#include "Probe.h"
#include <d3d11_1.h>
#include <d2d1_1.h>
#include <dwrite_1.h>

#pragma comment(lib, "d3d11.lib")
#pragma comment(lib, "dxgi.lib")
#pragma comment(lib, "d2d1.lib")
#pragma comment(lib, "dwrite.lib")

using namespace Microsoft::WRL;

namespace ProbeD2D
{
    Probe::Probe()
    {
    }

    static bool Step(std::wstring& out, const wchar_t* what, HRESULT hr)
    {
        wchar_t line[256];
        swprintf_s(line, L"%s: %s (0x%08X)\n", what, SUCCEEDED(hr) ? L"OK" : L"FAIL", (unsigned)hr);
        out += line;
        return SUCCEEDED(hr);
    }

    // The tile renderer's recipe: D3D device -> D2D device/context -> bitmap on a D3D texture -> draw shapes and DirectWrite text
    // -> read the pixels back from a staging texture.
    Platform::String^ Probe::Run()
    {
        std::wstring out;
        wchar_t line[256];
        const UINT size = 256;

        ComPtr<ID3D11Device> device;
        ComPtr<ID3D11DeviceContext> context;
        D3D_FEATURE_LEVEL levels[] = { D3D_FEATURE_LEVEL_9_3, D3D_FEATURE_LEVEL_9_1 };
        D3D_FEATURE_LEVEL got;
        if (!Step(out, L"D3D11CreateDevice(BGRA)", D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, D3D11_CREATE_DEVICE_BGRA_SUPPORT,
            levels, 2, D3D11_SDK_VERSION, &device, &got, &context)))
        {
            return ref new Platform::String(out.c_str());
        }

        D3D11_TEXTURE2D_DESC desc = {};
        desc.Width = size;
        desc.Height = size;
        desc.MipLevels = 1;
        desc.ArraySize = 1;
        desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
        desc.SampleDesc.Count = 1;
        desc.Usage = D3D11_USAGE_DEFAULT;
        desc.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE;
        ComPtr<ID3D11Texture2D> target;
        if (!Step(out, L"CreateTexture2D(render target)", device->CreateTexture2D(&desc, nullptr, &target)))
        {
            return ref new Platform::String(out.c_str());
        }

        D2D1_FACTORY_OPTIONS options = {};
        ComPtr<ID2D1Factory1> factory;
        if (!Step(out, L"D2D1CreateFactory(ID2D1Factory1)", D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, __uuidof(ID2D1Factory1), &options,
            reinterpret_cast<void**>(factory.GetAddressOf()))))
        {
            return ref new Platform::String(out.c_str());
        }

        ComPtr<IDXGIDevice> dxgiDevice;
        device.As(&dxgiDevice);
        ComPtr<ID2D1Device> d2dDevice;
        if (!Step(out, L"ID2D1Factory1::CreateDevice", factory->CreateDevice(dxgiDevice.Get(), &d2dDevice)))
        {
            return ref new Platform::String(out.c_str());
        }

        ComPtr<ID2D1DeviceContext> d2d;
        if (!Step(out, L"CreateDeviceContext", d2dDevice->CreateDeviceContext(D2D1_DEVICE_CONTEXT_OPTIONS_NONE, &d2d)))
        {
            return ref new Platform::String(out.c_str());
        }

        ComPtr<IDXGISurface> surface;
        target.As(&surface);
        D2D1_BITMAP_PROPERTIES1 bitmapProps = D2D1::BitmapProperties1(D2D1_BITMAP_OPTIONS_TARGET | D2D1_BITMAP_OPTIONS_CANNOT_DRAW,
            D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED));
        ComPtr<ID2D1Bitmap1> bitmap;
        if (!Step(out, L"CreateBitmapFromDxgiSurface", d2d->CreateBitmapFromDxgiSurface(surface.Get(), &bitmapProps, &bitmap)))
        {
            return ref new Platform::String(out.c_str());
        }

        d2d->SetTarget(bitmap.Get());

        ComPtr<IDWriteFactory> dwrite;
        ComPtr<IDWriteTextFormat> format;
        bool haveText = Step(out, L"DWriteCreateFactory", DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory),
            reinterpret_cast<IUnknown**>(dwrite.GetAddressOf())));
        if (haveText)
        {
            haveText = Step(out, L"CreateTextFormat", dwrite->CreateTextFormat(L"Segoe WP", nullptr, DWRITE_FONT_WEIGHT_BOLD, DWRITE_FONT_STYLE_NORMAL,
                DWRITE_FONT_STRETCH_NORMAL, 28.0f, L"cs-cz", &format));
        }

        ComPtr<ID2D1SolidColorBrush> red;
        ComPtr<ID2D1SolidColorBrush> white;
        d2d->CreateSolidColorBrush(D2D1::ColorF(1.0f, 0.0f, 0.0f, 1.0f), &red);
        d2d->CreateSolidColorBrush(D2D1::ColorF(1.0f, 1.0f, 1.0f, 1.0f), &white);

        // A dashed, round-capped stroke: what the road and path styles need.
        D2D1_STROKE_STYLE_PROPERTIES1 strokeProps = D2D1::StrokeStyleProperties1(D2D1_CAP_STYLE_ROUND, D2D1_CAP_STYLE_ROUND, D2D1_CAP_STYLE_ROUND,
            D2D1_LINE_JOIN_ROUND, 10.0f, D2D1_DASH_STYLE_CUSTOM, 0.0f);
        float dashes[] = { 2.0f, 2.0f };
        ComPtr<ID2D1StrokeStyle1> stroke;
        bool strokeOk = Step(out, L"CreateStrokeStyle(custom dashes)", factory->CreateStrokeStyle(strokeProps, dashes, 2, &stroke));

        ComPtr<ID2D1PathGeometry> path;
        factory->CreatePathGeometry(&path);
        ComPtr<ID2D1GeometrySink> sink;
        path->Open(&sink);
        sink->BeginFigure(D2D1::Point2F(10, 200), D2D1_FIGURE_BEGIN_HOLLOW);
        sink->AddLine(D2D1::Point2F(120, 150));
        sink->AddLine(D2D1::Point2F(240, 230));
        sink->EndFigure(D2D1_FIGURE_END_OPEN);
        sink->Close();

        d2d->BeginDraw();
        d2d->Clear(D2D1::ColorF(0, 0, 0, 0));
        d2d->FillRectangle(D2D1::RectF(0, 0, 100, 50), red.Get());
        if (strokeOk)
        {
            d2d->DrawGeometry(path.Get(), white.Get(), 6.0f, stroke.Get());
        }

        if (haveText)
        {
            const wchar_t text[] = L"Příliš žluťoučký";
            d2d->DrawText(text, (UINT32)wcslen(text), format.Get(), D2D1::RectF(4, 70, 252, 120), white.Get());
        }

        bool drew = Step(out, L"EndDraw", d2d->EndDraw());

        // Throughput guess: many round-capped strokes in one BeginDraw/EndDraw.
        LARGE_INTEGER freq, t0, t1;
        QueryPerformanceFrequency(&freq);
        QueryPerformanceCounter(&t0);
        d2d->BeginDraw();
        for (int i = 0; i < 500; i++)
        {
            d2d->DrawGeometry(path.Get(), white.Get(), 3.0f + (i % 3), stroke.Get());
        }

        d2d->EndDraw();
        context->Flush();
        QueryPerformanceCounter(&t1);
        swprintf_s(line, L"500 dashed path strokes: %.1f ms (GPU work not waited for)\n", 1000.0 * (t1.QuadPart - t0.QuadPart) / freq.QuadPart);
        out += line;

        if (drew)
        {
            D3D11_TEXTURE2D_DESC stagingDesc = desc;
            stagingDesc.Usage = D3D11_USAGE_STAGING;
            stagingDesc.BindFlags = 0;
            stagingDesc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
            ComPtr<ID3D11Texture2D> staging;
            if (Step(out, L"CreateTexture2D(staging)", device->CreateTexture2D(&stagingDesc, nullptr, &staging)))
            {
                context->CopyResource(staging.Get(), target.Get());
                D3D11_MAPPED_SUBRESOURCE mapped = {};
                if (Step(out, L"Map(staging)", context->Map(staging.Get(), 0, D3D11_MAP_READ, 0, &mapped)))
                {
                    unsigned nonZero = 0, textArea = 0;
                    for (UINT y = 0; y < size; y++)
                    {
                        const unsigned* row = reinterpret_cast<const unsigned*>(static_cast<const char*>(mapped.pData) + y * mapped.RowPitch);
                        for (UINT x = 0; x < size; x++)
                        {
                            if (row[x] != 0)
                            {
                                nonZero++;
                                if (y >= 70 && y < 120)
                                {
                                    textArea++;
                                }
                            }
                        }
                    }

                    const unsigned* first = reinterpret_cast<const unsigned*>(mapped.pData);
                    swprintf_s(line, L"read back: pixel(0,0)=0x%08X (red fill expected 0xFFFF0000), non-empty pixels %u, in text band %u\n",
                        first[0], nonZero, textArea);
                    out += line;
                    context->Unmap(staging.Get(), 0);
                }
            }
        }

        return ref new Platform::String(out.c_str());
    }
}
