#pragma once

#include "pch.h"

namespace ProbeHybrid
{
    // Called on the DrawingSurface render thread once per frame, between BeginDraw and EndDraw of the surface texture.
    // The three pointers are ID3D11Device / ID3D11DeviceContext / ID3D11RenderTargetView, each with one reference added
    // for the callee (wrap them in SharpDX objects and dispose them).
    public delegate void FrameCallback(int64 device, int64 context, int64 renderTargetView, int width, int height);

    class HybridProvider;

    // Native DrawingSurface content provider: owns the D3D11 device and the surface texture, and lets managed code draw.
    public ref class HybridHost sealed
    {
    public:
        HybridHost();

        property int RenderWidth;
        property int RenderHeight;
        property FrameCallback^ Callback;

        Windows::Phone::Graphics::Interop::IDrawingSurfaceContentProvider^ CreateContentProvider();

        // Counters from the render thread (connect, getTexture, callback entered/returned) for the status line.
        Platform::String^ Diagnostics();

    private:
        Microsoft::WRL::ComPtr<HybridProvider> m_provider;
    };

    // Direct2D + DirectWrite drawing into a texture that managed code (SharpDX) created on the shared device.
    public ref class TextureDrawer sealed
    {
    public:
        static Platform::String^ DrawText(int64 devicePtr, int64 texturePtr, Platform::String^ text);
    };
}
