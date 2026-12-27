using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

internal static class HalProbe
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate IntPtr GetConnectedDevice(ref IntPtr output);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibrary(string fileName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetProcAddress(IntPtr module, string procedureName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FreeLibrary(IntPtr module);

    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        string path = args.Length > 0
            ? args[0]
            : @"C:\Program Files\ASUS\Aac_Mouse\AacMouseHal_x64.dll";

        IntPtr module = LoadLibrary(path);
        if (module == IntPtr.Zero)
        {
            Console.WriteLine("LoadLibrary failed: " + Marshal.GetLastWin32Error());
            return 1;
        }

        try
        {
            string[] names = new string[]
            {
                "_getConnectedDevice@4",
                "getConnectedDevice"
            };

            IntPtr procedure = IntPtr.Zero;
            string exportName = null;
            for (int index = 0; index < names.Length; index++)
            {
                procedure = GetProcAddress(module, names[index]);
                if (procedure != IntPtr.Zero)
                {
                    exportName = names[index];
                    break;
                }
            }

            if (procedure == IntPtr.Zero)
            {
                List<string> exportNames = ReadExportNames(path);
                Console.WriteLine("Exports:");
                for (int index = 0; index < exportNames.Count; index++)
                {
                    Console.WriteLine("  " + exportNames[index]);
                    if (exportName == null &&
                        exportNames[index].IndexOf(
                            "ConnectedDevice",
                            StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        exportName = exportNames[index];
                    }
                }

                if (exportName != null)
                {
                    procedure = GetProcAddress(module, exportName);
                }

                if (procedure == IntPtr.Zero)
                {
                    Console.WriteLine("GetConnectedDevice export was not found.");
                    return 2;
                }
            }

            Console.WriteLine("Export:       " + exportName);
            GetConnectedDevice getConnectedDevice =
                (GetConnectedDevice)Marshal.GetDelegateForFunctionPointer(
                    procedure,
                    typeof(GetConnectedDevice));

            IntPtr output = IntPtr.Zero;
            IntPtr returned = getConnectedDevice(ref output);

            Console.WriteLine("Returned:     " + FormatPointer(returned));
            Console.WriteLine("Output:       " + FormatPointer(output));

            IntPtr candidate = returned != IntPtr.Zero ? returned : output;
            if (candidate != IntPtr.Zero)
            {
                PrintVtable(candidate);
            }
        }
        catch (Exception exception)
        {
            Console.WriteLine("Probe error:  " + exception.GetType().Name);
            Console.WriteLine("Message:      " + exception.Message);
            return 3;
        }
        finally
        {
            FreeLibrary(module);
        }

        return 0;
    }

    private static void PrintVtable(IntPtr objectPointer)
    {
        try
        {
            IntPtr vtable = Marshal.ReadIntPtr(objectPointer);
            Console.WriteLine("Vtable:       " + FormatPointer(vtable));

            for (int index = 0; index < 32; index++)
            {
                IntPtr method = Marshal.ReadIntPtr(vtable, index * IntPtr.Size);
                if (method == IntPtr.Zero)
                {
                    break;
                }

                Console.WriteLine(string.Format(
                    "  vtable[{0,2}] {1}",
                    index,
                    FormatPointer(method)));
            }
        }
        catch (Exception exception)
        {
            Console.WriteLine("Vtable error: " + exception.GetType().Name);
        }
    }

    private static string FormatPointer(IntPtr value)
    {
        return "0x" + value.ToInt64().ToString("X");
    }

    private static List<string> ReadExportNames(string path)
    {
        byte[] file = File.ReadAllBytes(path);
        List<string> names = new List<string>();

        int peOffset = ReadInt32(file, 0x3C);
        int optionalHeader = peOffset + 24;
        int sectionCount = ReadUInt16(file, peOffset + 6);
        int optionalHeaderSize = ReadUInt16(file, peOffset + 20);
        int sectionTable = optionalHeader + optionalHeaderSize;
        int exportRva = ReadInt32(file, optionalHeader + 112);
        if (exportRva == 0)
        {
            return names;
        }

        int exportOffset = RvaToOffset(
            file,
            exportRva,
            sectionTable,
            sectionCount);
        int nameCount = ReadInt32(file, exportOffset + 24);
        int nameTableRva = ReadInt32(file, exportOffset + 32);
        int nameTableOffset = RvaToOffset(
            file,
            nameTableRva,
            sectionTable,
            sectionCount);

        for (int index = 0; index < nameCount; index++)
        {
            int nameRva = ReadInt32(file, nameTableOffset + index * 4);
            int nameOffset = RvaToOffset(
                file,
                nameRva,
                sectionTable,
                sectionCount);
            names.Add(ReadNullTerminatedString(file, nameOffset));
        }

        return names;
    }

    private static int RvaToOffset(
        byte[] file,
        int rva,
        int sectionTable,
        int sectionCount)
    {
        for (int index = 0; index < sectionCount; index++)
        {
            int offset = sectionTable + index * 40;
            int virtualSize = ReadInt32(file, offset + 8);
            int virtualAddress = ReadInt32(file, offset + 12);
            int rawSize = ReadInt32(file, offset + 16);
            int rawOffset = ReadInt32(file, offset + 20);

            if (rva >= virtualAddress &&
                rva < virtualAddress + Math.Max(virtualSize, rawSize))
            {
                return rawOffset + rva - virtualAddress;
            }
        }

        return rva;
    }

    private static ushort ReadUInt16(byte[] data, int offset)
    {
        return (ushort)(data[offset] | (data[offset + 1] << 8));
    }

    private static int ReadInt32(byte[] data, int offset)
    {
        return data[offset] |
            (data[offset + 1] << 8) |
            (data[offset + 2] << 16) |
            (data[offset + 3] << 24);
    }

    private static string ReadNullTerminatedString(byte[] data, int offset)
    {
        int end = offset;
        while (end < data.Length && data[end] != 0)
        {
            end++;
        }

        return Encoding.ASCII.GetString(data, offset, end - offset);
    }
}
