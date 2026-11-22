#include "pch.h"
#include "Probe.h"
#include <dwrite_1.h>

#pragma comment(lib, "dwrite.lib")

using namespace Microsoft::WRL;

namespace ProbeDWrite
{
    Probe::Probe()
    {
    }

    // DirectWrite on its own (no Direct2D): factory, system fonts, text layout and its measured size.
    Platform::String^ Probe::Run()
    {
        std::wstring out;
        wchar_t line[256];

        ComPtr<IDWriteFactory> factory;
        HRESULT hr = DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory), reinterpret_cast<IUnknown**>(factory.GetAddressOf()));
        swprintf_s(line, L"DWriteCreateFactory: %s (0x%08X)\n", SUCCEEDED(hr) ? L"OK" : L"FAIL", (unsigned)hr);
        out += line;
        if (FAILED(hr))
        {
            return ref new Platform::String(out.c_str());
        }

        ComPtr<IDWriteFontCollection> fonts;
        hr = factory->GetSystemFontCollection(&fonts, FALSE);
        swprintf_s(line, L"GetSystemFontCollection: %s (0x%08X)\n", SUCCEEDED(hr) ? L"OK" : L"FAIL", (unsigned)hr);
        out += line;
        if (SUCCEEDED(hr))
        {
            UINT32 index = 0;
            BOOL exists = FALSE;
            fonts->FindFamilyName(L"Segoe WP", &index, &exists);
            swprintf_s(line, L"  %u font families, \"Segoe WP\" %s\n", (unsigned)fonts->GetFontFamilyCount(), exists ? L"found" : L"NOT found");
            out += line;
        }

        ComPtr<IDWriteTextFormat> format;
        hr = factory->CreateTextFormat(L"Segoe WP", nullptr, DWRITE_FONT_WEIGHT_BOLD, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL,
            20.0f, L"cs-cz", &format);
        swprintf_s(line, L"CreateTextFormat: %s (0x%08X)\n", SUCCEEDED(hr) ? L"OK" : L"FAIL", (unsigned)hr);
        out += line;
        if (FAILED(hr))
        {
            return ref new Platform::String(out.c_str());
        }

        // "Prilis zlutoucky kun" with the Czech letters spelled as escapes.
        const wchar_t text[] = L"Příliš žluťoučký kůň";
        ComPtr<IDWriteTextLayout> layout;
        hr = factory->CreateTextLayout(text, (UINT32)wcslen(text), format.Get(), 400.0f, 100.0f, &layout);
        swprintf_s(line, L"CreateTextLayout: %s (0x%08X)\n", SUCCEEDED(hr) ? L"OK" : L"FAIL", (unsigned)hr);
        out += line;
        if (SUCCEEDED(hr))
        {
            DWRITE_TEXT_METRICS metrics = {};
            hr = layout->GetMetrics(&metrics);
            swprintf_s(line, L"GetMetrics: %s, text size %.1f x %.1f px\n", SUCCEEDED(hr) ? L"OK" : L"FAIL", metrics.width, metrics.height);
            out += line;
        }

        return ref new Platform::String(out.c_str());
    }
}
