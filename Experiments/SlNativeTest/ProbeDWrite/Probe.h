#pragma once

namespace ProbeDWrite
{
    public ref class Probe sealed
    {
    public:
        Probe();
        Platform::String^ Run();
    };
}
