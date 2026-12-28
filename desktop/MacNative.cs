using System.Runtime.InteropServices;
using System.Text;

namespace PcMonitor;

/// <summary>The few macOS system calls the app needs.</summary>
internal static partial class Mac
{
    private const string Sys = "/usr/lib/libSystem.dylib";
    private const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string IOKit = "/System/Library/Frameworks/IOKit.framework/IOKit";
    private const uint Utf8 = 0x08000100;

    [LibraryImport(Sys)] internal static partial uint mach_host_self();
    [LibraryImport(Sys)] internal static partial int host_statistics(uint host, int flavor, [Out] uint[] info, ref uint count);
    [LibraryImport(Sys)] internal static partial int host_statistics64(uint host, int flavor, [Out] uint[] info, ref uint count);
    [LibraryImport(Sys, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int sysctlbyname(string name, [Out] byte[]? value, ref nint length, nint newValue, nint newLength);

    [LibraryImport(CF)] internal static partial void CFRelease(nint o);
    [LibraryImport(CF)] private static partial nint CFGetTypeID(nint o);
    [LibraryImport(CF)] private static partial nint CFStringGetTypeID();
    [LibraryImport(CF)] private static partial nint CFNumberGetTypeID();
    [LibraryImport(CF)] private static partial nint CFDictionaryGetTypeID();
    [LibraryImport(CF)] private static partial nint CFDataGetTypeID();
    [LibraryImport(CF)] private static partial nint CFDataGetLength(nint data);
    [LibraryImport(CF)] private static partial nint CFDataGetBytePtr(nint data);
    [LibraryImport(CF, StringMarshalling = StringMarshalling.Utf8)] private static partial nint CFStringCreateWithCString(nint allocator, string s, uint encoding);
    [LibraryImport(CF)] private static partial byte CFStringGetCString(nint s, [Out] byte[] buffer, nint size, uint encoding);
    [LibraryImport(CF)] private static partial byte CFNumberGetValue(nint number, nint type, out double value);
    [LibraryImport(CF)] private static partial nint CFNumberCreate(nint allocator, nint type, in int value);
    [LibraryImport(CF)] private static partial nint CFDictionaryGetValue(nint dictionary, nint key);
    [LibraryImport(CF)] private static partial nint CFDictionaryCreate(nint allocator, [In] nint[] keys, [In] nint[] values, nint count, nint keyCallBacks, nint valueCallBacks);
    [LibraryImport(CF)] private static partial nint CFArrayGetCount(nint array);
    [LibraryImport(CF)] private static partial nint CFArrayGetValueAtIndex(nint array, nint index);

    [LibraryImport(IOKit, StringMarshalling = StringMarshalling.Utf8)] private static partial nint IOServiceMatching(string name);
    [LibraryImport(IOKit)] private static partial uint IOServiceGetMatchingService(uint port, nint matching);
    [LibraryImport(IOKit)] private static partial int IOServiceGetMatchingServices(uint port, nint matching, out uint iterator);
    [LibraryImport(IOKit)] private static partial uint IOIteratorNext(uint iterator);
    [LibraryImport(IOKit)] private static partial int IOObjectRelease(uint o);
    [LibraryImport(IOKit, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint IORegistryEntrySearchCFProperty(uint entry, string plane, nint key, nint allocator, uint options);
    [LibraryImport(IOKit)] private static partial int IOServiceOpen(uint service, uint task, uint type, out uint connection);
    [LibraryImport(IOKit)] private static partial int IOServiceClose(uint connection);
    [LibraryImport(IOKit)] private static partial int IOConnectCallStructMethod(uint connection, uint selector, [In] byte[] input, nint inputSize, [Out] byte[] output, ref nint outputSize);

    [LibraryImport(IOKit)] private static partial nint IOHIDEventSystemClientCreate(nint allocator);
    [LibraryImport(IOKit)] private static partial int IOHIDEventSystemClientSetMatching(nint client, nint matching);
    [LibraryImport(IOKit)] private static partial nint IOHIDEventSystemClientCopyServices(nint client);
    [LibraryImport(IOKit)] private static partial nint IOHIDServiceClientCopyProperty(nint service, nint key);
    [LibraryImport(IOKit)] private static partial nint IOHIDServiceClientCopyEvent(nint service, long type, int options, long timestamp);
    [LibraryImport(IOKit)] private static partial double IOHIDEventGetFloatValue(nint e, int field);

    internal static byte[]? Sysctl(string name)
    {
        nint length = 0;
        if (sysctlbyname(name, null, ref length, 0, 0) != 0 || length <= 0) return null;
        var value = new byte[length];
        return sysctlbyname(name, value, ref length, 0, 0) == 0 ? value[..(int)length] : null;
    }

    internal static string? SysctlText(string name) => Sysctl(name) is { } b ? Encoding.UTF8.GetString(b).TrimEnd('\0') : null;

    private static nint Str(string s) => CFStringCreateWithCString(0, s, Utf8);

    /// <summary>Turns a CF object into string, double or a dictionary lookup; releases nothing.</summary>
    private static object? Value(nint o)
    {
        if (o == 0) return null;
        nint type = CFGetTypeID(o);
        if (type == CFStringGetTypeID())
        {
            var buffer = new byte[512];
            return CFStringGetCString(o, buffer, buffer.Length, Utf8) != 0 ? Encoding.UTF8.GetString(buffer, 0, Array.IndexOf(buffer, (byte)0)) : null;
        }
        if (type == CFNumberGetTypeID()) return CFNumberGetValue(o, 13 /* double */, out var d) != 0 ? d : null;
        if (type == CFDataGetTypeID()) // names on Intel Macs are raw bytes
        {
            var bytes = new byte[CFDataGetLength(o)];
            Marshal.Copy(CFDataGetBytePtr(o), bytes, 0, bytes.Length);
            return Encoding.UTF8.GetString(bytes).TrimEnd('\0');
        }
        return null;
    }

    /// <summary>Hardware nodes of a class, each valid only while it is being enumerated.</summary>
    internal static IEnumerable<uint> Services(string className)
    {
        if (IOServiceGetMatchingServices(0, IOServiceMatching(className), out uint iterator) != 0) yield break;
        try
        {
            while (IOIteratorNext(iterator) is var service and not 0)
                try { yield return service; }
                finally { IOObjectRelease(service); }
        }
        finally { IOObjectRelease(iterator); }
    }

    /// <summary>A property of a node or of one of the nodes above it; with a name, an entry of that dictionary.</summary>
    internal static object? Property(uint service, string key, string? entry = null)
    {
        nint k = Str(key), found = IORegistryEntrySearchCFProperty(service, "IOService", k, 0, 3 /* recursive, parents */);
        CFRelease(k);
        if (found == 0) return null;
        try
        {
            if (entry is null) return Value(found);
            if (CFGetTypeID(found) != CFDictionaryGetTypeID()) return null;
            nint e = Str(entry);
            try { return Value(CFDictionaryGetValue(found, e)); }
            finally { CFRelease(e); }
        }
        finally { CFRelease(found); }
    }

    internal static double? NumberOf(uint service, string key, string entry) => Property(service, key, entry) as double?;

    /// <summary>Temperature sensors of Apple Silicon, by name.</summary>
    internal sealed class Thermometers
    {
        private readonly nint _client;
        private readonly nint _product = Str("Product");

        internal Thermometers()
        {
            _client = IOHIDEventSystemClientCreate(0);
            if (_client == 0) return;
            nint[] keys = [Str("PrimaryUsagePage"), Str("PrimaryUsage")];
            nint[] values = [CFNumberCreate(0, 3 /* int */, 0xff00 /* Apple */), CFNumberCreate(0, 3, 5 /* temperature */)];
            var cf = NativeLibrary.Load(CF);
            nint matching = CFDictionaryCreate(0, keys, values, 2,
                NativeLibrary.GetExport(cf, "kCFTypeDictionaryKeyCallBacks"), NativeLibrary.GetExport(cf, "kCFTypeDictionaryValueCallBacks"));
            IOHIDEventSystemClientSetMatching(_client, matching);
            foreach (var o in keys.Concat(values).Append(matching)) CFRelease(o);
        }

        internal List<(string Name, double Celsius)> Read()
        {
            var result = new List<(string, double)>();
            nint services = _client == 0 ? 0 : IOHIDEventSystemClientCopyServices(_client);
            if (services == 0) return result;
            for (nint i = 0, n = CFArrayGetCount(services); i < n; i++)
            {
                nint service = CFArrayGetValueAtIndex(services, i);
                nint name = IOHIDServiceClientCopyProperty(service, _product);
                nint e = IOHIDServiceClientCopyEvent(service, 15 /* temperature */, 0, 0);
                if (name != 0 && e != 0 && Value(name) is string s && IOHIDEventGetFloatValue(e, 15 << 16) is > 0 and < 150 and var t)
                    result.Add((s, t));
                if (name != 0) CFRelease(name);
                if (e != 0) CFRelease(e);
            }
            CFRelease(services);
            return result;
        }
    }

    /// <summary>The system management controller: fans on every Mac, temperatures on Intel ones.</summary>
    internal sealed class Smc : IDisposable
    {
        private readonly uint _connection;

        internal Smc()
        {
            uint service = IOServiceGetMatchingService(0, IOServiceMatching("AppleSMC"));
            if (service == 0) return;
            uint self = (uint)Marshal.ReadInt32(NativeLibrary.GetExport(NativeLibrary.Load(Sys), "mach_task_self_"));
            if (IOServiceOpen(service, self, 0, out _connection) != 0) _connection = 0;
            IOObjectRelease(service);
        }

        // Layout of the 80-byte SMCKeyData structure: key at 0, data size at 28, data type at 32, result at 40, command at 42, value at 48.
        private byte[]? Call(byte[] input)
        {
            var output = new byte[80];
            nint size = output.Length;
            return IOConnectCallStructMethod(_connection, 2, input, input.Length, output, ref size) == 0 && output[40] == 0 ? output : null;
        }

        internal double? Read(string key)
        {
            if (_connection == 0) return null;
            var input = new byte[80];
            BitConverter.TryWriteBytes(input, (uint)(key[0] << 24 | key[1] << 16 | key[2] << 8 | key[3]));
            input[42] = 9; // describe
            if (Call(input) is not { } info) return null;
            Array.Copy(info, 28, input, 28, 4);
            input[42] = 5; // read
            if (Call(input) is not { } data) return null;
            uint t = BitConverter.ToUInt32(info, 32);
            var type = new string([(char)(t >> 24), (char)(t >> 16 & 255), (char)(t >> 8 & 255), (char)(t & 255)]);
            int big = data[48] << 8 | data[49];
            return type switch
            {
                "flt " => BitConverter.ToSingle(data, 48),
                "ui8 " => data[48],
                "ui16" => big,
                "fpe2" => big / 4.0,
                "sp78" => (short)big / 256.0,
                _ => null,
            };
        }

        public void Dispose() { if (_connection != 0) IOServiceClose(_connection); }
    }
}
