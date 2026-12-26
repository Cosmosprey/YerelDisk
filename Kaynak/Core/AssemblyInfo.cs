using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// Every P/Invoke targets a Windows system DLL; load them from System32 only (CA5392).
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

[assembly: InternalsVisibleTo("YerelDisk")]
[assembly: InternalsVisibleTo("YerelDisk.Wpf.Tests")]
[assembly: InternalsVisibleTo("YerelDisk.Application")]
[assembly: InternalsVisibleTo("YerelDisk.Application.Tests")]
