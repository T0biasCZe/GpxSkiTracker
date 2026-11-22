#pragma once

namespace ProbeCompiler
{
    public ref class Probe sealed
    {
    public:
        Probe();
        Platform::String^ Run();
    };
}
