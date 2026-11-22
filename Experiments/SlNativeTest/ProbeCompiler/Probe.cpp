#include "pch.h"
#include "Probe.h"
#include <d3dcompiler.h>

#pragma comment(lib, "d3dcompiler.lib")

using namespace Microsoft::WRL;

namespace ProbeCompiler
{
    Probe::Probe()
    {
    }

    static const char Hlsl[] =
        "cbuffer C : register(b0) { float4x4 wvp; float4 tint; };\n"
        "Texture2D tex : register(t0);\n"
        "SamplerState smp : register(s0);\n"
        "struct VSIn { float3 pos : POSITION; float2 uv : TEXCOORD0; };\n"
        "struct PSIn { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };\n"
        "PSIn VS(VSIn i) { PSIn o; o.pos = mul(float4(i.pos, 1), wvp); o.uv = i.uv; return o; }\n"
        "float4 PS(PSIn i) : SV_TARGET { return tex.Sample(smp, i.uv) * tint; }\n";

    static void Compile(std::wstring& out, const char* entry, const char* profile)
    {
        wchar_t line[512];
        ComPtr<ID3DBlob> code;
        ComPtr<ID3DBlob> errors;
        HRESULT hr = D3DCompile(Hlsl, sizeof(Hlsl) - 1, "probe.hlsl", nullptr, nullptr, entry, profile, 0, 0, &code, &errors);
        swprintf_s(line, L"D3DCompile %S/%S: %s (0x%08X)", entry, profile, SUCCEEDED(hr) ? L"OK" : L"FAIL", (unsigned)hr);
        out += line;
        if (SUCCEEDED(hr))
        {
            swprintf_s(line, L", %u bytes of bytecode", (unsigned)code->GetBufferSize());
            out += line;
        }
        else if (errors)
        {
            out += L"\n  ";
            out += std::wstring(static_cast<const char*>(errors->GetBufferPointer()), static_cast<const char*>(errors->GetBufferPointer()) + errors->GetBufferSize());
        }

        out += L"\n";
    }

    // HLSL compiler at run time: the 3D renderer compiles its shaders from strings on start-up.
    Platform::String^ Probe::Run()
    {
        std::wstring out;
        Compile(out, "VS", "vs_4_0_level_9_3");
        Compile(out, "PS", "ps_4_0_level_9_3");
        return ref new Platform::String(out.c_str());
    }
}
