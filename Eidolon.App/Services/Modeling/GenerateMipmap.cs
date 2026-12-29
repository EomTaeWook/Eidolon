using System.Runtime.InteropServices;

namespace Eidolon.App.Services.Modeling
{
    // Avalonia does not expose this OpenGL function.
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    internal delegate void GenerateMipmap(int target);
}
