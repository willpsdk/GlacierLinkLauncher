using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

static class Start
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct StartupInfo
    {
        public int size;
        public string reserved, desktop, title;
        public int x, y, width, height, charsX, charsY, fill, flags;
        public short show, reserved2;
        public IntPtr reserved3, input, output, error;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInfo
    {
        public IntPtr process, thread;
        public int processId, threadId;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcessW(string app, StringBuilder command, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr environment, string folder, ref StartupInfo start, out ProcessInfo info);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr VirtualAllocEx(IntPtr process, IntPtr address, UIntPtr size, uint type, uint protect);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool WriteProcessMemory(IntPtr process, IntPtr address, byte[] data, UIntPtr size, out UIntPtr written);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr CreateRemoteThread(IntPtr process, IntPtr attributes, UIntPtr stack, IntPtr start, IntPtr parameter, uint flags, IntPtr id);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
    static extern IntPtr GetProcAddress(IntPtr module, string name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandleW(string name);
    [DllImport("kernel32.dll")]
    static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll")]
    static extern bool GetExitCodeThread(IntPtr thread, out uint code);
    [DllImport("kernel32.dll")]
    static extern uint ResumeThread(IntPtr thread);
    [DllImport("kernel32.dll")]
    static extern bool TerminateProcess(IntPtr process, uint code);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);
    public static Process WithLibrary(string exe, string arguments, string folder, string library)
    {
        var start = new StartupInfo();
        start.size = Marshal.SizeOf(typeof(StartupInfo));
        ProcessInfo info;
        if (!CreateProcessW(exe, new StringBuilder("\"" + exe + "\" " + arguments), IntPtr.Zero, IntPtr.Zero, false, 4, IntPtr.Zero, folder, ref start, out info))
            throw new IOException("Could not start HITMAN (Windows error " + Marshal.GetLastWin32Error() + ").");
        bool running = false;
        try
        {
            byte[] path = Encoding.Unicode.GetBytes(library + "\0");
            UIntPtr size = (UIntPtr)path.Length, written;
            IntPtr memory = VirtualAllocEx(info.process, IntPtr.Zero, size, 0x3000, 4);
            if (memory == IntPtr.Zero || !WriteProcessMemory(info.process, memory, path, size, out written))
                throw new IOException("Could not hand the mod loader to HITMAN (Windows error " + Marshal.GetLastWin32Error() + ").");
            IntPtr thread = CreateRemoteThread(info.process, IntPtr.Zero, UIntPtr.Zero, GetProcAddress(GetModuleHandleW("kernel32.dll"), "LoadLibraryW"), memory, 0, IntPtr.Zero);
            if (thread == IntPtr.Zero)
                throw new IOException("Could not load the mod loader into HITMAN (Windows error " + Marshal.GetLastWin32Error() + "). Check your antivirus.");
            uint code = 0;
            bool done = WaitForSingleObject(thread, 60000) == 0 && GetExitCodeThread(thread, out code);
            CloseHandle(thread);
            if (!done || code == 0)
                throw new IOException("Windows refused to load the mod loader. Check your antivirus and Smart App Control.");
            var process = Process.GetProcessById(info.processId);
            var open = process.Handle;
            ResumeThread(info.thread);
            running = true;
            return process;
        }
        finally
        {
            if (!running)
                TerminateProcess(info.process, 1);
            CloseHandle(info.thread);
            CloseHandle(info.process);
        }
    }
}
