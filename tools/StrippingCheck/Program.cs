using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Dorfgemeinschaft.StrippingCheck;

/// <summary>
/// Lists every type, method and field an assembly uses from a set of other assemblies that those
/// assemblies do not define. Usage: <c>StrippingCheck &lt;plugin.dll&gt; &lt;game Managed dir&gt; [dir whose assemblies replace the game's] ...</c>.
/// Exit code 0: all found; 1: something is missing; 2: wrong arguments.
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length < 2 || !File.Exists(args[0]) || !Directory.Exists(args[1]))
        {
            Console.Error.WriteLine("usage: StrippingCheck <assembly> <game Managed directory> [replacement directories ...]");
            return 2;
        }

        // Assemblies in a replacement directory (BepInEx's unstripped core libraries, for example)
        // are what the game really loads; the checked set is what is left.
        var replaced = new HashSet<string>(
            args.Skip(2).Where(Directory.Exists).SelectMany(d => Directory.GetFiles(d, "*.dll")).Select(Path.GetFileNameWithoutExtension)!,
            StringComparer.OrdinalIgnoreCase);
        using var game = new AssemblySet(args[1], replaced);
        using var plugin = Module.Open(args[0]);

        var missing = Checker.FindMissing(plugin, game);
        foreach (var line in missing)
        {
            Console.Error.WriteLine($"error: {Path.GetFileName(args[0])} uses {line}, which the game's assemblies do not contain (stripped).");
        }

        Console.WriteLine(missing.Count == 0
            ? $"Stripping check: every member {Path.GetFileName(args[0])} uses from the game exists."
            : $"Stripping check: {missing.Count} missing.");
        return missing.Count == 0 ? 0 : 1;
    }
}

/// <summary>One loaded assembly file.</summary>
internal sealed class Module : IDisposable
{
    private readonly PEReader pe;
    private Dictionary<string, TypeDefinitionHandle>? types;

    private Module(PEReader pe, string name)
    {
        this.pe = pe;
        Reader = pe.GetMetadataReader();
        Name = name;
        Names = new TypeNames(Reader);
    }

    public MetadataReader Reader { get; }

    public string Name { get; }

    public TypeNames Names { get; }

    /// <summary>Type definitions by full name, built on first use.</summary>
    public Dictionary<string, TypeDefinitionHandle> Types
    {
        get
        {
            if (types == null)
            {
                types = new Dictionary<string, TypeDefinitionHandle>(StringComparer.Ordinal);
                foreach (var handle in Reader.TypeDefinitions)
                {
                    types.TryAdd(Names.Of(handle), handle);
                }
            }

            return types;
        }
    }

    /// <summary>Reads the whole file at once: the game folder may sit on a slow (network or WSL) drive.</summary>
    public static Module Open(string path)
    {
        using var stream = File.OpenRead(path);
        return new(new PEReader(stream, PEStreamOptions.PrefetchEntireImage), Path.GetFileNameWithoutExtension(path));
    }

    public void Dispose() => pe.Dispose();
}

/// <summary>The game's assemblies that are checked against, opened on demand.</summary>
internal sealed class AssemblySet : IDisposable
{
    private readonly string directory;
    private readonly HashSet<string> replaced;
    private readonly Dictionary<string, Module?> open = new(StringComparer.OrdinalIgnoreCase);

    public AssemblySet(string directory, HashSet<string> replaced)
    {
        this.directory = directory;
        this.replaced = replaced;
    }

    /// <summary>The game assembly of that name if it is checked; null for assemblies outside the game or replaced at run time.</summary>
    public Module? Get(string assemblyName)
    {
        if (open.TryGetValue(assemblyName, out var module))
        {
            return module;
        }

        var path = Path.Combine(directory, assemblyName + ".dll");
        module = !replaced.Contains(assemblyName) && File.Exists(path) ? Module.Open(path) : null;
        open[assemblyName] = module;
        return module;
    }

    public void Dispose()
    {
        foreach (var module in open.Values)
        {
            module?.Dispose();
        }
    }
}

/// <summary>Full type names ("Namespace.Outer/Inner") for definitions and references of one module.</summary>
internal sealed class TypeNames
{
    private readonly MetadataReader reader;

    public TypeNames(MetadataReader reader) => this.reader = reader;

    public string Of(TypeDefinitionHandle handle)
    {
        var type = reader.GetTypeDefinition(handle);
        var name = reader.GetString(type.Name);
        var declaring = type.GetDeclaringType();
        return declaring.IsNil ? Qualify(reader.GetString(type.Namespace), name) : Of(declaring) + "/" + name;
    }

    public string Of(TypeReferenceHandle handle)
    {
        var type = reader.GetTypeReference(handle);
        var name = reader.GetString(type.Name);
        return type.ResolutionScope.Kind == HandleKind.TypeReference
            ? Of((TypeReferenceHandle)type.ResolutionScope) + "/" + name
            : Qualify(reader.GetString(type.Namespace), name);
    }

    /// <summary>Assembly a type reference points to (the outermost type's scope for nested types).</summary>
    public string? AssemblyOf(TypeReferenceHandle handle)
    {
        var scope = reader.GetTypeReference(handle).ResolutionScope;
        return scope.Kind switch
        {
            HandleKind.TypeReference => AssemblyOf((TypeReferenceHandle)scope),
            HandleKind.AssemblyReference => reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)scope).Name),
            _ => null,
        };
    }

    private static string Qualify(string ns, string name) => ns.Length == 0 ? name : ns + "." + name;
}

/// <summary>Writes signatures as text, so that a reference and a definition in different files can be compared.</summary>
internal sealed class SignatureText : ISignatureTypeProvider<string, object?>
{
    private readonly TypeNames names;

    public SignatureText(TypeNames names) => this.names = names;

    public string GetPrimitiveType(PrimitiveTypeCode typeCode) => "System." + typeCode switch
    {
        PrimitiveTypeCode.Void => "Void",
        PrimitiveTypeCode.Boolean => "Boolean",
        PrimitiveTypeCode.Char => "Char",
        PrimitiveTypeCode.SByte => "SByte",
        PrimitiveTypeCode.Byte => "Byte",
        PrimitiveTypeCode.Int16 => "Int16",
        PrimitiveTypeCode.UInt16 => "UInt16",
        PrimitiveTypeCode.Int32 => "Int32",
        PrimitiveTypeCode.UInt32 => "UInt32",
        PrimitiveTypeCode.Int64 => "Int64",
        PrimitiveTypeCode.UInt64 => "UInt64",
        PrimitiveTypeCode.Single => "Single",
        PrimitiveTypeCode.Double => "Double",
        PrimitiveTypeCode.String => "String",
        PrimitiveTypeCode.IntPtr => "IntPtr",
        PrimitiveTypeCode.UIntPtr => "UIntPtr",
        PrimitiveTypeCode.Object => "Object",
        PrimitiveTypeCode.TypedReference => "TypedReference",
        _ => typeCode.ToString(),
    };

    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => names.Of(handle);

    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => names.Of(handle);

    public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) =>
        reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

    public string GetSZArrayType(string elementType) => elementType + "[]";

    public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[" + new string(',', shape.Rank - 1) + "]";

    public string GetByReferenceType(string elementType) => elementType + "&";

    public string GetPointerType(string elementType) => elementType + "*";

    public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) =>
        genericType + "<" + string.Join(",", typeArguments) + ">";

    public string GetGenericTypeParameter(object? genericContext, int index) => "!" + index;

    public string GetGenericMethodParameter(object? genericContext, int index) => "!!" + index;

    // Modifiers (modreq/modopt) do not take part in matching here.
    public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;

    public string GetPinnedType(string elementType) => elementType;

    public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr(" + Method(signature) + ")";

    public static string Method(MethodSignature<string> signature) =>
        (signature.Header.IsInstance ? "instance " : "static ")
        + (signature.GenericParameterCount > 0 ? "<" + signature.GenericParameterCount + "> " : string.Empty)
        + signature.ReturnType + " (" + string.Join(",", signature.ParameterTypes) + ")";
}

internal static class Checker
{
    public static List<string> FindMissing(Module plugin, AssemblySet game)
    {
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        var reader = plugin.Reader;
        var text = new SignatureText(plugin.Names);

        foreach (var handle in reader.TypeReferences)
        {
            var assembly = plugin.Names.AssemblyOf(handle);
            var module = assembly == null ? null : game.Get(assembly);
            if (module != null && FindType(module, game, plugin.Names.Of(handle)) == null)
            {
                missing.Add($"type {plugin.Names.Of(handle)} [{assembly}]");
            }
        }

        foreach (var handle in reader.MemberReferences)
        {
            var member = reader.GetMemberReference(handle);
            if (!TryGetParent(plugin, member.Parent, out var typeName, out var assembly))
            {
                continue;
            }

            var module = game.Get(assembly);
            if (module == null)
            {
                continue;
            }

            var name = reader.GetString(member.Name);
            var kind = member.GetKind();
            var signature = kind == MemberReferenceKind.Method
                ? SignatureText.Method(member.DecodeMethodSignature(text, null))
                : member.DecodeFieldSignature(text, null);
            if (!MemberExists(module, game, typeName, name, kind, signature))
            {
                missing.Add($"{(kind == MemberReferenceKind.Method ? "method" : "field")} {typeName}::{name} {signature} [{assembly}]");
            }
        }

        return missing.ToList();
    }

    /// <summary>The type a member reference belongs to, if it is a type in another assembly.</summary>
    private static bool TryGetParent(Module plugin, EntityHandle parent, out string typeName, out string assembly)
    {
        typeName = assembly = string.Empty;
        var reader = plugin.Reader;
        if (parent.Kind == HandleKind.TypeSpecification)
        {
            // Generic instance such as Callback<T>: the member belongs to its generic definition.
            var blob = reader.GetBlobReader(reader.GetTypeSpecification((TypeSpecificationHandle)parent).Signature);
            if (blob.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance)
            {
                return false;
            }

            blob.ReadCompressedInteger();
            parent = blob.ReadTypeHandle();
        }

        if (parent.Kind != HandleKind.TypeReference)
        {
            return false;
        }

        var handle = (TypeReferenceHandle)parent;
        var name = plugin.Names.AssemblyOf(handle);
        if (name == null)
        {
            return false;
        }

        typeName = plugin.Names.Of(handle);
        assembly = name;
        return true;
    }

    private sealed record FoundType(Module Module, TypeDefinitionHandle Handle);

    /// <summary>Finds a type definition by full name, following type forwarders.</summary>
    private static FoundType? FindType(Module module, AssemblySet game, string fullName, int depth = 0)
    {
        if (module.Types.TryGetValue(fullName, out var handle))
        {
            return new FoundType(module, handle);
        }

        if (depth > 4)
        {
            return null;
        }

        foreach (var exportedHandle in module.Reader.ExportedTypes)
        {
            var exported = module.Reader.GetExportedType(exportedHandle);
            var ns = module.Reader.GetString(exported.Namespace);
            var name = (ns.Length == 0 ? string.Empty : ns + ".") + module.Reader.GetString(exported.Name);
            if (exported.IsForwarder && name == fullName && exported.Implementation.Kind == HandleKind.AssemblyReference)
            {
                var target = module.Reader.GetString(module.Reader.GetAssemblyReference((AssemblyReferenceHandle)exported.Implementation).Name);
                var targetModule = game.Get(target);
                return targetModule == null ? null : FindType(targetModule, game, fullName, depth + 1);
            }
        }

        return null;
    }

    /// <summary>Looks for the member on the type and its base types.</summary>
    private static bool MemberExists(Module module, AssemblySet game, string typeName, string name, MemberReferenceKind kind, string signature)
    {
        var found = FindType(module, game, typeName);
        for (var depth = 0; found != null && depth < 16; depth++)
        {
            var reader = found.Module.Reader;
            var text = new SignatureText(found.Module.Names);
            var type = reader.GetTypeDefinition(found.Handle);
            if (kind == MemberReferenceKind.Method)
            {
                foreach (var handle in type.GetMethods())
                {
                    var method = reader.GetMethodDefinition(handle);
                    if (reader.GetString(method.Name) == name && SignatureText.Method(method.DecodeSignature(text, null)) == signature)
                    {
                        return true;
                    }
                }
            }
            else
            {
                foreach (var handle in type.GetFields())
                {
                    var field = reader.GetFieldDefinition(handle);
                    if (reader.GetString(field.Name) == name && field.DecodeSignature(text, null) == signature)
                    {
                        return true;
                    }
                }
            }

            found = BaseOf(found, game);
        }

        return false;
    }

    private static FoundType? BaseOf(FoundType type, AssemblySet game)
    {
        var reader = type.Module.Reader;
        var baseType = reader.GetTypeDefinition(type.Handle).BaseType;
        if (baseType.IsNil)
        {
            // System.Object and interfaces.
            return null;
        }

        if (baseType.Kind == HandleKind.TypeSpecification)
        {
            var blob = reader.GetBlobReader(reader.GetTypeSpecification((TypeSpecificationHandle)baseType).Signature);
            if (blob.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance)
            {
                return null;
            }

            blob.ReadCompressedInteger();
            baseType = blob.ReadTypeHandle();
        }

        switch (baseType.Kind)
        {
            case HandleKind.TypeDefinition:
                return new FoundType(type.Module, (TypeDefinitionHandle)baseType);
            case HandleKind.TypeReference:
                var handle = (TypeReferenceHandle)baseType;
                var assembly = type.Module.Names.AssemblyOf(handle);
                var module = assembly == null ? null : game.Get(assembly);
                return module == null ? null : FindType(module, game, type.Module.Names.Of(handle));
            default:
                return null;
        }
    }
}
