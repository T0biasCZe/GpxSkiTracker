#include "pch.h"
#include "Probe.h"
#include <d3d11_1.h>

#pragma comment(lib, "d3d11.lib")

using namespace Microsoft::WRL;

namespace ProbeD3D
{
    Probe::Probe()
    {
    }

    // Control experiment: plain Direct3D 11 device, the thing every Silverlight 8.1 DrawingSurface sample uses.
    Platform::String^ Probe::Run()
    {
        std::wstring out;
        wchar_t line[256];

        ComPtr<ID3D11Device> device;
        ComPtr<ID3D11DeviceContext> context;
        D3D_FEATURE_LEVEL levels[] = { D3D_FEATURE_LEVEL_9_3, D3D_FEATURE_LEVEL_9_1 };
        D3D_FEATURE_LEVEL got = D3D_FEATURE_LEVEL_9_1;
        HRESULT hr = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, D3D11_CREATE_DEVICE_BGRA_SUPPORT,
            levels, 2, D3D11_SDK_VERSION, &device, &got, &context);
        swprintf_s(line, L"D3D11CreateDevice(BGRA): %s (0x%08X)\n", SUCCEEDED(hr) ? L"OK" : L"FAIL", (unsigned)hr);
        out += line;
        if (SUCCEEDED(hr))
        {
            swprintf_s(line, L"  feature level 0x%04X\n", (unsigned)got);
            out += line;
        }

        return ref new Platform::String(out.c_str());
    }
}
