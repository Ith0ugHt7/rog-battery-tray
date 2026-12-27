using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

internal static class HalComProbe
{
    private const string PowerLogString =
        "[MyAacRogP709Device][GetPowerInfo]power:%d,voltage:%d";

    private static readonly Guid ClassId =
        new Guid("68AB32E8-9C2B-4494-9921-E4E68F8B32A5");

    private static readonly Guid UnknownId =
        new Guid("00000000-0000-0000-C000-000000000046");

    private static byte[] ImageBytes;
    private static List<SectionInfo> ImageSections;
    private static List<RuntimeFunction> ImageFunctions;
    private static IntPtr ModuleBase;

    [DllImport("ole32.dll", PreserveSig = false)]
    private static extern void CoCreateInstance(
        ref Guid classId,
        IntPtr outerUnknown,
        uint classContext,
        ref Guid interfaceId,
        out IntPtr instance);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string moduleName);

    private sealed class SectionInfo
    {
        public string Name;
        public int VirtualAddress;
        public int VirtualSize;
        public int RawOffset;
        public int RawSize;
    }

    private struct RuntimeFunction
    {
        public int BeginAddress;
        public int EndAddress;
        public int UnwindInfoAddress;
    }

    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        string path = args.Length > 0
            ? args[0]
            : @"C:\Program Files\ASUS\Aac_Mouse\AacMouseHal_x64.dll";

        if (!File.Exists(path))
        {
            Console.WriteLine("DLL not found: " + path);
            return 1;
        }

        Guid classId = ClassId;
        Guid unknownId = UnknownId;
        IntPtr instance = IntPtr.Zero;

        try
        {
            CoCreateInstance(
                ref classId,
                IntPtr.Zero,
                1,
                ref unknownId,
                out instance);

            InitializeImage(path);
            Console.WriteLine("IUnknown:     " + Pointer(instance));
            PrintVtable(instance, 16);

            IntPtr powerFunction = LocatePowerFunction(path);
            Console.WriteLine("GetPowerInfo: " + Pointer(powerFunction));

            List<Guid> candidates = ExtractGuidCandidates(path);
            Console.WriteLine("GUID candidates: " + candidates.Count);
            Console.WriteLine();

            int supportedCount = 0;
            for (int index = 0; index < candidates.Count; index++)
            {
                Guid interfaceId = candidates[index];
                IntPtr interfacePointer;
                int result = Marshal.QueryInterface(
                    instance,
                    ref interfaceId,
                    out interfacePointer);

                if (result != 0 || interfacePointer == IntPtr.Zero)
                {
                    continue;
                }

                supportedCount++;
                Console.WriteLine("Supported:   " + interfaceId.ToString("B"));
                Console.WriteLine("Pointer:     " + Pointer(interfacePointer));
                PrintVtable(interfacePointer, 32);
                PrintFunctionMatches(interfacePointer, powerFunction, 32);
                Console.WriteLine();
                Marshal.Release(interfacePointer);
            }

            Console.WriteLine("Supported interfaces: " + supportedCount);
        }
        catch (Exception exception)
        {
            Console.WriteLine("Probe error:  " + exception.GetType().Name);
            Console.WriteLine("Message:      " + exception.Message);
            return 2;
        }
        finally
        {
            if (instance != IntPtr.Zero)
            {
                Marshal.Release(instance);
            }
        }

        return 0;
    }

    private static void PrintVtable(IntPtr objectPointer, int count)
    {
        IntPtr vtable = Marshal.ReadIntPtr(objectPointer);
        Console.WriteLine("Vtable:      " + Pointer(vtable));

        for (int index = 0; index < count; index++)
        {
            IntPtr method = IntPtr.Zero;
            try
            {
                method = Marshal.ReadIntPtr(vtable, index * IntPtr.Size);
            }
            catch
            {
                break;
            }

            if (method == IntPtr.Zero)
            {
                break;
            }

            Console.WriteLine(string.Format(
                "  [{0,2}] {1}",
                index,
                DescribeMethod(method)));
        }
    }

    private static void InitializeImage(string path)
    {
        ImageBytes = File.ReadAllBytes(path);
        ImageSections = ReadSections(ImageBytes);

        int peOffset = ReadInt32(ImageBytes, 0x3C);
        int optionalHeader = peOffset + 24;
        int exceptionDirectoryRva = ReadInt32(
            ImageBytes,
            optionalHeader + 112 + 3 * 8);
        int exceptionDirectorySize = ReadInt32(
            ImageBytes,
            optionalHeader + 112 + 3 * 8 + 4);
        int exceptionOffset = RvaToOffset(ImageSections, exceptionDirectoryRva);
        ImageFunctions = new List<RuntimeFunction>();

        for (int offset = exceptionOffset;
            offset < exceptionOffset + exceptionDirectorySize;
            offset += 12)
        {
            RuntimeFunction function = new RuntimeFunction();
            function.BeginAddress = ReadInt32(ImageBytes, offset);
            function.EndAddress = ReadInt32(ImageBytes, offset + 4);
            function.UnwindInfoAddress = ReadInt32(ImageBytes, offset + 8);
            ImageFunctions.Add(function);
        }

        ModuleBase = GetModuleHandle("AacMouseHal_x64.dll");
    }

    private static string DescribeMethod(IntPtr method)
    {
        if (ModuleBase == IntPtr.Zero || method.ToInt64() < ModuleBase.ToInt64())
        {
            return Pointer(method);
        }

        long rvaValue = method.ToInt64() - ModuleBase.ToInt64();
        if (rvaValue > int.MaxValue)
        {
            return Pointer(method) + " (outside)";
        }

        int rva = (int)rvaValue;
        RuntimeFunction owner = FindOwner(ImageFunctions, rva);
        if (owner.BeginAddress == 0)
        {
            return string.Format("{0} (no pdata)", Pointer(method));
        }

        return string.Format(
            "{0} rva={1:X} func={2:X}-{3:X}",
            Pointer(method),
            rva,
            owner.BeginAddress,
            owner.EndAddress);
    }

    private static void PrintFunctionMatches(
        IntPtr objectPointer,
        IntPtr functionPointer,
        int count)
    {
        if (functionPointer == IntPtr.Zero)
        {
            return;
        }

        IntPtr vtable = Marshal.ReadIntPtr(objectPointer);
        for (int index = 0; index < count; index++)
        {
            IntPtr method = Marshal.ReadIntPtr(vtable, index * IntPtr.Size);
            if (method == functionPointer)
            {
                Console.WriteLine("  GetPowerInfo vtable slot: " + index);
            }
        }
    }

    private static IntPtr LocatePowerFunction(string path)
    {
        byte[] file = File.ReadAllBytes(path);
        List<SectionInfo> sections = ReadSections(file);
        int peOffset = ReadInt32(file, 0x3C);
        int optionalHeader = peOffset + 24;
        int exceptionDirectoryRva = ReadInt32(file, optionalHeader + 112 + 3 * 8);
        int exceptionDirectorySize = ReadInt32(file, optionalHeader + 112 + 3 * 8 + 4);

        byte[] powerStringBytes = Encoding.ASCII.GetBytes(PowerLogString);
        int powerStringOffset = FindBytes(
            file,
            powerStringBytes);
        bool powerStringIsUnicode = false;
        if (powerStringOffset < 0)
        {
            powerStringBytes = Encoding.Unicode.GetBytes(PowerLogString);
            powerStringOffset = FindBytes(
                file,
                powerStringBytes);
            powerStringIsUnicode = powerStringOffset >= 0;
        }

        if (powerStringOffset < 0)
        {
            Console.WriteLine("Power log string was not found.");
            return IntPtr.Zero;
        }

        int powerStringRva = OffsetToRva(sections, powerStringOffset);
        long imageBase = ReadInt64(file, optionalHeader + 24);
        int exceptionOffset = RvaToOffset(sections, exceptionDirectoryRva);
        List<RuntimeFunction> functions = new List<RuntimeFunction>();
        for (int offset = exceptionOffset;
            offset < exceptionOffset + exceptionDirectorySize;
            offset += 12)
        {
            RuntimeFunction function = new RuntimeFunction();
            function.BeginAddress = ReadInt32(file, offset);
            function.EndAddress = ReadInt32(file, offset + 4);
            function.UnwindInfoAddress = ReadInt32(file, offset + 8);
            functions.Add(function);
        }

        for (int sectionIndex = 0; sectionIndex < sections.Count; sectionIndex++)
        {
            SectionInfo section = sections[sectionIndex];
            if (section.Name != ".text")
            {
                continue;
            }

            int start = section.RawOffset;
            int end = section.RawOffset + section.RawSize;
            for (int offset = start; offset < end - 7; offset++)
            {
                if ((file[offset] != 0x48 && file[offset] != 0x4C) ||
                    file[offset + 1] != 0x8D ||
                    (file[offset + 2] & 0xC7) != 0x05)
                {
                    continue;
                }

                int displacement = ReadInt32(file, offset + 3);
                int instructionRva = section.VirtualAddress + offset - start;
                int targetRva = instructionRva + 7 + displacement;
                if (targetRva < powerStringRva ||
                    targetRva >= powerStringRva + powerStringBytes.Length)
                {
                    continue;
                }

                RuntimeFunction owner = FindOwner(functions, instructionRva);
                Console.WriteLine(string.Format(
                    "Power log xref RVA: {0:X} ({1}, string+{2})",
                    instructionRva,
                    powerStringIsUnicode ? "Unicode" : "ASCII",
                    targetRva - powerStringRva));

                IntPtr module = GetModuleHandle("AacMouseHal_x64.dll");
                if (module == IntPtr.Zero || owner.BeginAddress == 0)
                {
                    return IntPtr.Zero;
                }

                Console.WriteLine(string.Format(
                    "Power function RVA: {0:X}-{1:X}",
                    owner.BeginAddress,
                    owner.EndAddress));

                PrintBytes(
                    file,
                    RvaToOffset(sections, owner.BeginAddress),
                    Math.Min(96, owner.EndAddress - owner.BeginAddress));
                return new IntPtr(module.ToInt64() + owner.BeginAddress);
            }
        }

        return LocateIndirectPowerFunction(
            file,
            sections,
            functions,
            powerStringRva,
            imageBase);
    }

    private static IntPtr LocateIndirectPowerFunction(
        byte[] file,
        List<SectionInfo> sections,
        List<RuntimeFunction> functions,
        int powerStringRva,
        long imageBase)
    {
        List<int> targets = new List<int>();
        targets.Add(powerStringRva);

        for (int depth = 0; depth < 2; depth++)
        {
            int initialTargetCount = targets.Count;
            for (int targetIndex = 0; targetIndex < initialTargetCount; targetIndex++)
            {
                int targetRva = targets[targetIndex];
                for (int sectionIndex = 0; sectionIndex < sections.Count; sectionIndex++)
                {
                    SectionInfo section = sections[sectionIndex];
                    if (section.Name != ".rdata" && section.Name != ".data")
                    {
                        continue;
                    }

                    int start = section.RawOffset;
                    int end = section.RawOffset + section.RawSize - 8;
                    for (int offset = start; offset <= end; offset++)
                    {
                        long value = ReadInt64(file, offset);
                        if (value == imageBase + targetRva ||
                            value == targetRva)
                        {
                            int pointerRva = section.VirtualAddress +
                                offset - section.RawOffset;
                            if (!targets.Contains(pointerRva))
                            {
                                targets.Add(pointerRva);
                            }
                        }
                    }
                }
            }
        }

        Console.WriteLine("Indirect targets: " + targets.Count);
        for (int targetIndex = 0; targetIndex < targets.Count; targetIndex++)
        {
            Console.WriteLine(string.Format(
                "  target RVA {0:X}",
                targets[targetIndex]));
        }

        IntPtr module = GetModuleHandle("AacMouseHal_x64.dll");
        for (int sectionIndex = 0; sectionIndex < sections.Count; sectionIndex++)
        {
            SectionInfo section = sections[sectionIndex];
            if (section.Name != ".text")
            {
                continue;
            }

            int start = section.RawOffset;
            int end = section.RawOffset + section.RawSize;
            for (int offset = start; offset < end - 7; offset++)
            {
                if ((file[offset] != 0x48 && file[offset] != 0x4C) ||
                    file[offset + 1] != 0x8D ||
                    (file[offset + 2] & 0xC7) != 0x05)
                {
                    continue;
                }

                int displacement = ReadInt32(file, offset + 3);
                int instructionRva = section.VirtualAddress + offset - start;
                int targetRva = instructionRva + 7 + displacement;
                if (!targets.Contains(targetRva))
                {
                    continue;
                }

                RuntimeFunction owner = FindOwner(functions, instructionRva);
                if (owner.BeginAddress == 0)
                {
                    continue;
                }

                Console.WriteLine(string.Format(
                    "Indirect xref RVA: {0:X} -> {1:X}",
                    instructionRva,
                    targetRva));
                Console.WriteLine(string.Format(
                    "Indirect function RVA: {0:X}-{1:X}",
                    owner.BeginAddress,
                    owner.EndAddress));
                PrintBytes(
                    file,
                    RvaToOffset(sections, owner.BeginAddress),
                    Math.Min(128, owner.EndAddress - owner.BeginAddress));

                if (module != IntPtr.Zero)
                {
                    return new IntPtr(module.ToInt64() + owner.BeginAddress);
                }
            }
        }

        return IntPtr.Zero;
    }

    private static RuntimeFunction FindOwner(
        List<RuntimeFunction> functions,
        int rva)
    {
        RuntimeFunction result = new RuntimeFunction();
        for (int index = 0; index < functions.Count; index++)
        {
            RuntimeFunction function = functions[index];
            if (rva >= function.BeginAddress && rva < function.EndAddress)
            {
                return function;
            }
        }

        return result;
    }

    private static void PrintBytes(byte[] file, int offset, int count)
    {
        StringBuilder text = new StringBuilder();
        for (int index = 0; index < count; index++)
        {
            if (index > 0)
            {
                text.Append(' ');
            }

            text.Append(file[offset + index].ToString("X2"));
        }

        Console.WriteLine("Prologue:     " + text);
    }

    private static List<SectionInfo> ReadSections(byte[] file)
    {
        List<SectionInfo> sections = new List<SectionInfo>();
        int peOffset = ReadInt32(file, 0x3C);
        int sectionCount = ReadUInt16(file, peOffset + 6);
        int optionalHeaderSize = ReadUInt16(file, peOffset + 20);
        int sectionOffset = peOffset + 24 + optionalHeaderSize;

        for (int index = 0; index < sectionCount; index++)
        {
            int offset = sectionOffset + index * 40;
            SectionInfo section = new SectionInfo();
            section.Name = Encoding.ASCII.GetString(file, offset, 8).TrimEnd('\0');
            section.VirtualSize = ReadInt32(file, offset + 8);
            section.VirtualAddress = ReadInt32(file, offset + 12);
            section.RawSize = ReadInt32(file, offset + 16);
            section.RawOffset = ReadInt32(file, offset + 20);
            sections.Add(section);
        }

        return sections;
    }

    private static int OffsetToRva(List<SectionInfo> sections, int offset)
    {
        for (int index = 0; index < sections.Count; index++)
        {
            SectionInfo section = sections[index];
            if (offset >= section.RawOffset &&
                offset < section.RawOffset + section.RawSize)
            {
                return section.VirtualAddress + offset - section.RawOffset;
            }
        }

        return offset;
    }

    private static int RvaToOffset(List<SectionInfo> sections, int rva)
    {
        for (int index = 0; index < sections.Count; index++)
        {
            SectionInfo section = sections[index];
            int size = Math.Max(section.VirtualSize, section.RawSize);
            if (rva >= section.VirtualAddress &&
                rva < section.VirtualAddress + size)
            {
                return section.RawOffset + rva - section.VirtualAddress;
            }
        }

        return rva;
    }

    private static int FindBytes(byte[] data, byte[] pattern)
    {
        for (int offset = 0; offset <= data.Length - pattern.Length; offset++)
        {
            bool match = true;
            for (int index = 0; index < pattern.Length; index++)
            {
                if (data[offset + index] != pattern[index])
                {
                    match = false;
                    break;
                }
            }

            if (match)
            {
                return offset;
            }
        }

        return -1;
    }

    private static List<Guid> ExtractGuidCandidates(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        List<Guid> candidates = new List<Guid>();
        HashSet<string> seen = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase);

        AddCandidate(candidates, seen, UnknownId);

        for (int offset = 0; offset <= data.Length - 16; offset++)
        {
            ushort version = ReadUInt16(data, offset + 6);
            int versionNumber = version >> 12;
            if (versionNumber < 1 || versionNumber > 5)
            {
                continue;
            }

            if ((data[offset + 8] & 0xC0) != 0x80)
            {
                continue;
            }

            byte[] guidBytes = new byte[16];
            Buffer.BlockCopy(data, offset, guidBytes, 0, 16);

            bool allZero = true;
            for (int index = 0; index < guidBytes.Length; index++)
            {
                if (guidBytes[index] != 0)
                {
                    allZero = false;
                    break;
                }
            }

            if (allZero)
            {
                continue;
            }

            AddCandidate(candidates, seen, new Guid(guidBytes));
        }

        return candidates;
    }

    private static void AddCandidate(
        List<Guid> candidates,
        HashSet<string> seen,
        Guid candidate)
    {
        string key = candidate.ToString("D");
        if (seen.Add(key))
        {
            candidates.Add(candidate);
        }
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

    private static long ReadInt64(byte[] data, int offset)
    {
        uint low = (uint)ReadInt32(data, offset);
        uint high = (uint)ReadInt32(data, offset + 4);
        return (long)(((ulong)high << 32) | low);
    }

    private static string Pointer(IntPtr value)
    {
        return "0x" + value.ToInt64().ToString("X");
    }
}
