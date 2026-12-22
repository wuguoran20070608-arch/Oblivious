// .NET 10 file-based app. Read the two PE files without loading the Windows app or editing generated sources.
// dotnet run --file Tools/CompareWinRT.cs -- <publish A> <generated A> <publish B> <generated B> <new csv>
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

if (args.Length != 5 || File.Exists(args[4]))
    throw new ArgumentException("Expected two pairs of publish/generated directories and a new CSV path.");

var opcodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
    .Select(f => (OpCode)f.GetValue(null)!).ToDictionary(op => unchecked((ushort)op.Value));
try
{
    Verify();
}
catch (Exception e) when (e is InvalidDataException or KeyNotFoundException or IOException)
{
    Console.Error.WriteLine("Mismatch or unsupported input: " + e.Message);
    Environment.ExitCode = 1;
}

void Verify()
{
    var first = Inspect(args[0], args[1]);
    var second = Inspect(args[2], args[3]);
    Console.WriteLine($"Same assembly bytes: {first.Assembly == second.Assembly}");
    Console.WriteLine($"Same WinRTCCWVtable.g.cs bytes: {first.Source == second.Source}");
    Compare("business and other generated signatures + IL", first.Methods, second.Methods);
    Compare("WinRT consumers", first.Mappings.Keys, second.Mappings.Keys);
    var rows = new List<string> { "Consumer,PreviousOrder,NewOrder,SameHelperName,SameCalls,AlignedIL,PreviousHelper,NewHelper,Interfaces" };
    int changes = 0;
    foreach (var (name, a) in first.Mappings.OrderBy(p => p.Key))
    {
        var b = second.Mappings[name];
        bool calls = a.Interfaces == b.Interfaces, body = a.Body == b.Body;
        if (!calls || !body) changes++;
        rows.Add($"{name},{a.Order},{b.Order},{a.Helper == b.Helper},{calls},{body},{a.Helper},{b.Helper},{a.Interfaces}");
    }
    File.WriteAllLines(args[4], rows);
    Console.WriteLine($"Compared {rows.Count-1} consumer mappings. Interface/signature/aligned IL differences: {changes}");
    if (changes != 0) throw new InvalidDataException("Projection mismatch");
}

static void Compare(string label, IEnumerable<string> a, IEnumerable<string> b)
{
    var x = a.Order(StringComparer.Ordinal).ToArray();
    var y = b.Order(StringComparer.Ordinal).ToArray();
    if (!x.SequenceEqual(y))
        throw new InvalidDataException($"{label} mismatch: {string.Join("\n", x.Except(y).Concat(y.Except(x)).Take(5))}");
    Console.WriteLine($"Equal {label}: {x.Length}");
}

static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
Snapshot Inspect(string publish, string generated)
{
    const string prefix = "WinRT.ObliviousVtableClasses.";
    string file = Directory.EnumerateFiles(generated, "WinRTCCWVtable.g.cs", SearchOption.AllDirectories).Single();
    var source = File.ReadAllText(file);
    var groups = Regex.Split(source, @"internal sealed class ").Skip(1).Select((text,i) =>
        (Helper:prefix + text.Split(' ')[0], Order:i+1, Code:text)).ToDictionary(x => x.Helper);
    byte[] bytes = File.ReadAllBytes(Path.Combine(publish, "Oblivious.dll"));
    using var stream = new MemoryStream(bytes, false);
    using var pe = new PEReader(stream);
    var m = pe.GetMetadataReader();
    if (pe.ReadDebugDirectory().Any(e => e.Type is DebugDirectoryEntryType.CodeView or DebugDirectoryEntryType.EmbeddedPortablePdb))
        throw new InvalidDataException("Debug symbols or CodeView in release");
    var meta = Encoding.ASCII.GetString(bytes);
    if (new[] {"VerifyAsync", "AuditLifecycle", "ExercisePlaces", "ReviewInputSession", "RecordedWeather",
        "AuditLocationLayout", "ReverseLookupChecks", "TryUseIsolatedWeather", "TestDevice"}.Any(s => meta.Contains(s, StringComparison.Ordinal)) ||
        !meta.Contains("ReadDeviceFix", StringComparison.Ordinal))
        throw new InvalidDataException("Unexpected release metadata");

    string TypeName(EntityHandle h)
    {
        if (h.Kind == HandleKind.TypeDefinition)
        {
            var type = m.GetTypeDefinition((TypeDefinitionHandle)h);
            var parent = type.GetDeclaringType();
            return (parent.IsNil ? m.GetString(type.Namespace) + "." : TypeName(parent) + "+") + m.GetString(type.Name);
        }
        if (h.Kind == HandleKind.TypeReference)
        {
            var type = m.GetTypeReference((TypeReferenceHandle)h);
            return (type.ResolutionScope.Kind == HandleKind.TypeReference ? TypeName(type.ResolutionScope) + "+" :
                m.GetString(type.Namespace) + ".") + m.GetString(type.Name);
        }
        throw new InvalidDataException($"Unexpected WinRT token kind: {h.Kind}");
    }

    string QualifiedType(EntityHandle handle)
    {
        if (handle.Kind == HandleKind.TypeDefinition) return "[self]" + TypeName(handle);
        var scope = handle;
        while (scope.Kind == HandleKind.TypeReference)
            scope = m.GetTypeReference((TypeReferenceHandle)scope).ResolutionScope;
        if (scope.Kind != HandleKind.AssemblyReference)
            throw new InvalidDataException($"Unexpected type scope: {scope.Kind}");
        var assembly = m.GetAssemblyReference((AssemblyReferenceHandle)scope);
        return $"[{m.GetString(assembly.Name)}/{assembly.Version}/{m.GetString(assembly.Culture)}/" +
            $"{Convert.ToHexString(m.GetBlobBytes(assembly.PublicKeyOrToken))}/{assembly.Flags}]{TypeName(handle)}";
    }

    // A signature can itself contain TypeDefOrRef indices, including the modreq on get_IID.
    // Resolve them against each PE. Keep assembly identity, modifiers, calling convention and order.
    var types = new ProjectionTypes(QualifiedType);
    string MemberSignature(MemberReference member) => member.GetKind() switch
    {
        MemberReferenceKind.Field => "field " + member.DecodeFieldSignature(types, null),
        MemberReferenceKind.Method => ProjectionTypes.Method(member.DecodeMethodSignature(types, null)),
        _ => throw new InvalidDataException("Unknown WinRT member kind")
    };

    // Only the generated GetExposedInterfaces methods need token alignment. Preserve instruction order.
    string Align(byte[] il)
    {
        var result = new StringBuilder();
        for (int i = 0; i < il.Length;)
        {
            ushort code = il[i++];
            if (code == 0xfe) code = (ushort)(0xfe00 | il[i++]);
            var op = opcodes[code];
            result.Append(op.Name).Append(' ');
            switch (op.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.InlineVar: result.Append(BitConverter.ToUInt16(il,i)); i+=2; break;
                case OperandType.ShortInlineVar:
                case OperandType.ShortInlineI: result.Append(il[i++]); break;
                case OperandType.InlineI: result.Append(BitConverter.ToInt32(il,i)); i+=4; break;
                case OperandType.InlineType:
                case OperandType.InlineField:
                case OperandType.InlineMethod:
                    var h = MetadataTokens.EntityHandle(BitConverter.ToInt32(il,i));
                    i += 4;
                    if (h.Kind == HandleKind.MemberReference)
                    {
                        var member = m.GetMemberReference((MemberReferenceHandle)h);
                        result.Append(QualifiedType(member.Parent)).Append("::").Append(m.GetString(member.Name))
                            .Append('/').Append(MemberSignature(member));
                    }
                    else result.Append(QualifiedType(h));
                    break;
                default: throw new InvalidDataException($"Unexpected operand in WinRT helper: {op}");
            }
            result.Append('|');
        }
        return result.ToString();
    }

    var methods = new List<string>();
    var projections = new Dictionary<string,string>();
    var consumers = new Dictionary<string,string>();
    var bodies = new Dictionary<string,string>();
    foreach (var handle in m.TypeDefinitions)
    {
        var definition = m.GetTypeDefinition(handle);
        var name = TypeName(handle);
        foreach (var attrHandle in definition.GetCustomAttributes())
        {
            var attr = m.GetCustomAttribute(attrHandle);
            if (attr.Constructor.Kind != HandleKind.MemberReference) continue;
            var owner = m.GetMemberReference((MemberReferenceHandle)attr.Constructor).Parent;
            if (owner.Kind != HandleKind.TypeReference || TypeName(owner) != "WinRT.WinRTExposedTypeAttribute") continue;
            var blob = m.GetBlobReader(attr.Value);
            if (blob.ReadUInt16() != 1) throw new InvalidDataException("Attribute prolog");
            string helper = (blob.ReadSerializedString() ?? throw new InvalidDataException("null helper")).Split(',')[0];
            consumers.Add(name, helper);
        }
        foreach (var mh in definition.GetMethods())
        {
            var method = m.GetMethodDefinition(mh);
            bool helper = name.StartsWith(prefix, StringComparison.Ordinal);
            var descriptor = helper ? ProjectionTypes.Method(method.DecodeSignature(types, null))
                : Convert.ToHexString(m.GetBlobBytes(method.Signature));
            var signature = $"{m.GetString(method.Name)} {(int)method.Attributes} {descriptor}";
            var il = method.RelativeVirtualAddress == 0 ? [] : pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!;
            if (!helper) methods.Add($"{name} {signature} {Hash(il)}");
            else if (m.GetString(method.Name) == "GetExposedInterfaces") bodies.Add(name, signature + " " + Align(il));
            else if (m.GetString(method.Name) == ".ctor") projections.Add(name,signature + " " + Hash(il));
            else throw new InvalidDataException("New WinRT helper method requires review");
        }
    }
    var mappings = new Dictionary<string,Mapping>();
    foreach (var (consumer,helper) in consumers)
    {
        var cls = groups[helper];
        var fileName = consumer.Replace('+','_')+".WinRTVtable.g.cs";
        var annotation = File.ReadAllText(Path.Combine(Path.GetDirectoryName(file)!, fileName));
        if (!annotation.Contains("typeof(global::"+helper+")", StringComparison.Ordinal)) throw new InvalidDataException(consumer);
        var slots = Regex.Matches(cls.Code, @"IID = global::([\w.]+)\.IID,\s+Vtable = global::\1\.AbiToProjectionVftablePtr");
        string interfaces = string.Join(" | ",slots.Select(s => s.Groups[1].Value));
        if (slots.Count == 0 || slots.Count != Regex.Matches(cls.Code, @"IID = ").Count) throw new InvalidDataException(helper);
        mappings.Add(consumer,new(cls.Order,helper,interfaces,projections[helper] + " " + bodies[helper]));
    }
    if (mappings.Count == 0 || groups.Count != bodies.Count || bodies.Count != consumers.Values.Distinct().Count())
        throw new InvalidDataException("Incomplete source-to-PE mapping");
    Console.WriteLine($"Methods {m.MethodDefinitions.Count}, helpers {groups.Count}, mappings {mappings.Count}, no CodeView or QA entries");
    return new(Hash(bytes), Hash(File.ReadAllBytes(file)),methods,mappings);
}
record Mapping(int Order,string Helper,string Interfaces,string Body);
record Snapshot(string Assembly,string Source,List<string> Methods,Dictionary<string,Mapping> Mappings);

// This verifier supports only the metadata shapes needed by the generated helpers.
// Reject unfamiliar signatures until their comparison rules have been reviewed.
sealed class ProjectionTypes(Func<EntityHandle,string> name) : ISignatureTypeProvider<string,object?>
{
    public static string Method(MethodSignature<string> signature) =>
        $"{signature.Header.RawValue:X2}/{signature.GenericParameterCount}/{signature.RequiredParameterCount}" +
        $"({string.Join(",", signature.ParameterTypes)})->{signature.ReturnType}";
    public string GetPrimitiveType(PrimitiveTypeCode code) => code.ToString();
    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte kind) =>
        $"{kind:X2}:{name(handle)}";
    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte kind) =>
        $"{kind:X2}:{name(handle)}";
    public string GetModifiedType(string modifier, string type, bool required) =>
        (required ? "modreq(" : "modopt(") + modifier + ")" + type;
    public string GetByReferenceType(string type) => type + "&";
    public string GetSZArrayType(string type) => type + "[]";
    public string GetPointerType(string type) => type + "*";
    public string GetPinnedType(string type) => "pinned " + type;

    static string Unknown() => throw new InvalidDataException("Unsupported WinRT helper signature");
    public string GetGenericMethodParameter(object? context, int index) => Unknown();
    public string GetGenericTypeParameter(object? context, int index) => Unknown();
    public string GetGenericInstantiation(string type, System.Collections.Immutable.ImmutableArray<string> args) => Unknown();
    public string GetArrayType(string type, ArrayShape shape) => Unknown();
    public string GetFunctionPointerType(MethodSignature<string> signature) => Unknown();
    public string GetTypeFromSpecification(MetadataReader reader, object? context, TypeSpecificationHandle handle, byte kind) => Unknown();
}
