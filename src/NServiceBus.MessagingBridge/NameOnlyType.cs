using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;

// Stands in for an event type the bridge cannot load, reporting what the former Reflection.Emit type reported.
// See docs/decisions/2026-12-16-subscribe-with-name-only-event-types.md
sealed class NameOnlyType : TypeDelegator
{
    public static NameOnlyType Create(string messageType)
    {
        var parts = messageType.Split(',', StringSplitOptions.RemoveEmptyEntries);
        var assembly = new NameOnlyAssembly(parts.Length > 1 ? parts[1] : UnknownAssemblyName);
        var nestedParts = parts[0].Split('+', StringSplitOptions.RemoveEmptyEntries);

        NameOnlyType? type = null;
        foreach (var nestedPart in nestedParts)
        {
            type = new NameOnlyType(nestedPart, type, assembly);
        }

        return type!;
    }

    NameOnlyType(string definedName, NameOnlyType? declaringType, NameOnlyAssembly assembly) : base(typeof(object))
    {
        this.declaringType = declaringType;
        this.assembly = assembly;

        if (declaringType is null)
        {
            (@namespace, var typeName) = SplitNamespace(definedName);
            name = Escape(typeName);
            fullName = @namespace is null ? name : $"{Escape(@namespace)}.{name}";
        }
        else
        {
            fullName = $"{declaringType.FullName}+{Escape(definedName)}";
            name = Escape(definedName);
            @namespace = declaringType.Namespace;
        }
    }

    public override string Name => name;

    public override string? Namespace => @namespace;

    public override string FullName => fullName;

    public override string AssemblyQualifiedName => $"{fullName}, {assembly.FullName}";

    public override Assembly Assembly => assembly;

    public override Module Module => throw new NotSupportedException($"'{fullName}' stands in for a type the bridge cannot load and has no module.");

    public override RuntimeTypeHandle TypeHandle => throw new NotSupportedException($"'{fullName}' stands in for a type the bridge cannot load and has no runtime type handle.");

    public override Type? DeclaringType => declaringType;

    public override Type? ReflectedType => declaringType;

    public override Type? BaseType => typeof(object);

    public override Type UnderlyingSystemType => this;

    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.Interfaces)]
    public override Type[] GetInterfaces() => [];

    public override object[] GetCustomAttributes(bool inherit) => [];

    public override object[] GetCustomAttributes(Type attributeType, bool inherit) => [];

    public override IList<CustomAttributeData> GetCustomAttributesData() => [];

    public override bool IsDefined(Type attributeType, bool inherit) => false;

    public override bool IsAssignableFrom([NotNullWhen(true)] Type? c) => c is not null && Equals(c);

    protected override TypeAttributes GetAttributeFlagsImpl() =>
        declaringType is null ? TypeAttributes.Public : TypeAttributes.NestedPrivate;

    public override bool Equals(object? o) => o is NameOnlyType other && other.fullName == fullName;

    public override bool Equals(Type? o) => Equals((object?)o);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(fullName);

    public override string ToString() => fullName;

    // Splits like TypeBuilder: a leading dot belongs to the name, and so does one dot directly before the last one.
    static (string? Namespace, string Name) SplitNamespace(string definedName)
    {
        var lastDot = definedName.LastIndexOf('.');
        if (lastDot <= 0)
        {
            return (null, definedName);
        }

        if (definedName[lastDot - 1] == '.')
        {
            lastDot--;
        }

        return (lastDot > 0 ? definedName[..lastDot] : null, definedName[(lastDot + 1)..]);
    }

    // TypeBuilder escapes these characters in type names, so emitted types had them escaped too.
    static string Escape(string name)
    {
        var builder = new StringBuilder();
        foreach (var c in name)
        {
            if (c is '\\' or '[' or ']' or '*' or '&')
            {
                builder.Append('\\');
            }

            builder.Append(c);
        }

        return builder.ToString();
    }

    readonly string name;
    readonly string? @namespace;
    readonly string fullName;
    readonly NameOnlyType? declaringType;
    readonly NameOnlyAssembly assembly;

    const string UnknownAssemblyName = "NServiceBus.MessagingBridge.UnknownAssembly";

    sealed class NameOnlyAssembly : Assembly
    {
        public NameOnlyAssembly(string assemblyName)
        {
            name = new AssemblyName(new AssemblyName(assemblyName).Name!)
            {
                Version = new Version(0, 0, 0, 0),
                CultureInfo = CultureInfo.InvariantCulture
            };
            name.SetPublicKeyToken([]);
        }

        public override string FullName => name.FullName;

        public override AssemblyName GetName(bool copiedName) => (AssemblyName)name.Clone();

        public override bool IsDynamic => true;

        public override bool Equals(object? o) => o is NameOnlyAssembly other && other.FullName == FullName;

        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(FullName);

        public override string ToString() => FullName;

        readonly AssemblyName name;
    }
}
