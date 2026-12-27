using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using ComTypeKind = System.Runtime.InteropServices.ComTypes.TYPEKIND;

internal static class ComProbe
{
    private enum REGKIND
    {
        Default = 0,
        Register = 1,
        None = 2
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TYPEATTR
    {
        public Guid Guid;
        public int Lcid;
        public int Reserved;
        public int MemidConstructor;
        public int MemidDestructor;
        public IntPtr Schema;
        public int SizeInstance;
        public int TypeKind;
        public ushort FunctionCount;
        public ushort VariableCount;
        public ushort InterfaceCount;
        public ushort VtableSize;
        public ushort Alignment;
        public ushort TypeFlags;
        public ushort MajorVersion;
        public ushort MinorVersion;
        public TYPEDESC Alias;
        public IDLDESC TypeIdl;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TYPEDESC
    {
        public IntPtr Union;
        public short Vt;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IDLDESC
    {
        public IntPtr Reserved;
        public short Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ELEMDESC
    {
        public TYPEDESC Type;
        public PARAMDESC Param;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PARAMDESC
    {
        public IntPtr ParamData;
        public ushort Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FUNCDESC
    {
        public int MemberId;
        public IntPtr Code;
        public IntPtr ElementDescriptions;
        public short FunctionKind;
        public short InvokeKind;
        public short CallConv;
        public short ParameterCount;
        public short OptionalParameterCount;
        public short VtableOffset;
        public short CodeCount;
        public ELEMDESC ReturnDescription;
        public ushort FunctionFlags;
    }

    [DllImport("oleaut32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void LoadTypeLibEx(
        string fileName,
        REGKIND registerKind,
        out ITypeLib typeLibrary);

    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        string path = args.Length > 0
            ? args[0]
            : @"C:\Program Files\ASUS\Aac_Mouse\AacMouseHal_x64.dll";

        ITypeLib typeLibrary;
        try
        {
            LoadTypeLibEx(path, REGKIND.None, out typeLibrary);
        }
        catch (Exception exception)
        {
            Console.WriteLine("LoadTypeLibEx failed: " + exception.Message);
            return 1;
        }

        try
        {
            InspectTypeLibrary(typeLibrary);
        }
        finally
        {
            Marshal.ReleaseComObject(typeLibrary);
        }

        return 0;
    }

    private static void InspectTypeLibrary(ITypeLib typeLibrary)
    {
        string libraryName;
        string libraryDocumentation;
        int helpContext;
        string helpFile;
        typeLibrary.GetDocumentation(
            -1,
            out libraryName,
            out libraryDocumentation,
            out helpContext,
            out helpFile);

        Console.WriteLine("Type library: " + libraryName);
        if (!string.IsNullOrEmpty(libraryDocumentation))
        {
            Console.WriteLine("Description:  " + libraryDocumentation);
        }

        int typeInfoCount = typeLibrary.GetTypeInfoCount();
        Console.WriteLine("Types:        " + typeInfoCount);

        for (int index = 0; index < typeInfoCount; index++)
        {
            ITypeInfo typeInfo;
            typeLibrary.GetTypeInfo(index, out typeInfo);
            try
            {
                InspectTypeInfo(typeLibrary, typeInfo, index);
            }
            finally
            {
                Marshal.ReleaseComObject(typeInfo);
            }
        }
    }

    private static void InspectTypeInfo(
        ITypeLib typeLibrary,
        ITypeInfo typeInfo,
        int index)
    {
        string name;
        string documentation;
        int helpContext;
        string helpFile;
        typeInfo.GetDocumentation(
            -1,
            out name,
            out documentation,
            out helpContext,
            out helpFile);

        ComTypeKind typeKind;
        typeLibrary.GetTypeInfoType(index, out typeKind);

        IntPtr typeAttributePointer;
        typeInfo.GetTypeAttr(out typeAttributePointer);
        TYPEATTR attributes;
        try
        {
            attributes = (TYPEATTR)Marshal.PtrToStructure(
                typeAttributePointer,
                typeof(TYPEATTR));
        }
        finally
        {
            typeInfo.ReleaseTypeAttr(typeAttributePointer);
        }

        Console.WriteLine();
        Console.WriteLine(new string('-', 80));
        Console.WriteLine(string.Format(
            "{0}  kind={1}  IID={2}",
            string.IsNullOrEmpty(name) ? "(unnamed)" : name,
            TypeKindName(typeKind),
            attributes.Guid));

        if (!string.IsNullOrEmpty(documentation))
        {
            Console.WriteLine("Description: " + documentation);
        }

        Console.WriteLine(string.Format(
            "Methods: {0}  Vars: {1}  ImplTypes: {2}  Vtable: {3}",
            attributes.FunctionCount,
            attributes.VariableCount,
            attributes.InterfaceCount,
            attributes.VtableSize));

        for (int functionIndex = 0;
            functionIndex < attributes.FunctionCount;
            functionIndex++)
        {
            IntPtr functionPointer;
            typeInfo.GetFuncDesc(functionIndex, out functionPointer);
            try
            {
                FUNCDESC function = (FUNCDESC)Marshal.PtrToStructure(
                    functionPointer,
                    typeof(FUNCDESC));
                PrintFunction(typeInfo, function);
            }
            finally
            {
                typeInfo.ReleaseFuncDesc(functionPointer);
            }
        }
    }

    private static void PrintFunction(ITypeInfo typeInfo, FUNCDESC function)
    {
        string[] names = new string[Math.Max(1, function.ParameterCount + 1)];
        int nameCount = 0;
        try
        {
            typeInfo.GetNames(function.MemberId, names, names.Length, out nameCount);
        }
        catch
        {
            names[0] = "method_" + function.MemberId;
        }

        StringBuilder parameters = new StringBuilder();
        for (int index = 1; index < nameCount; index++)
        {
            if (parameters.Length > 0)
            {
                parameters.Append(", ");
            }

            parameters.Append(names[index]);
        }

        Console.WriteLine(string.Format(
            "  {0}({1})  invoke={2} params={3}",
            names[0],
            parameters,
            function.InvokeKind,
            function.ParameterCount));
    }

    private static string TypeKindName(ComTypeKind typeKind)
    {
        switch ((int)typeKind)
        {
            case 0:
                return "Enum";
            case 1:
                return "Record";
            case 2:
                return "Module";
            case 3:
                return "Interface";
            case 4:
                return "Dispatch";
            case 5:
                return "Coclass";
            case 6:
                return "Alias";
            case 7:
                return "Union";
            default:
                return typeKind.ToString();
        }
    }
}
