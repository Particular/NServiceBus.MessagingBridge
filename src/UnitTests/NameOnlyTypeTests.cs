using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using NServiceBus.Unicast.Messages;
using NUnit.Framework;

// Expected values are what the Reflection.Emit types that NameOnlyType replaces reported for the same names.
public class NameOnlyTypeTests
{
    [TestCase("Messages.OrderPlaced", "Messages.OrderPlaced", "OrderPlaced", "Messages", "NServiceBus.MessagingBridge.UnknownAssembly")]
    [TestCase("Messages.OrderPlaced, Contracts", "Messages.OrderPlaced", "OrderPlaced", "Messages", "Contracts")]
    [TestCase("Messages.OrderPlaced, Contracts, Version=1.2.0.0", "Messages.OrderPlaced", "OrderPlaced", "Messages", "Contracts")]
    [TestCase("Messages.OrderPlaced, Contracts, Version=1.2.0.0, Culture=neutral, PublicKeyToken=30ad4fe6b2a6aeed", "Messages.OrderPlaced", "OrderPlaced", "Messages", "Contracts")]
    [TestCase("NoNamespace, Contracts", "NoNamespace", "NoNamespace", null, "Contracts")]
    [TestCase("Foo`1[[Bar, Baz]], Asm", @"Foo`1\[\[Bar", @"Foo`1\[\[Bar", null, "Baz]]")]
    [TestCase(@"Ns.Weird*Name&Ref\Back, Asm", @"Ns.Weird\*Name\&Ref\\Back", @"Weird\*Name\&Ref\\Back", "Ns", "Asm")]
    [TestCase("Ns.Arr[], Asm", @"Ns.Arr\[\]", @"Arr\[\]", "Ns", "Asm")]
    [TestCase("Ns.Gen`1[[Ns.Arg, A]], X", @"Ns.Gen`1\[\[Ns.Arg", "Arg", "Ns.Gen`1[[Ns", "A]]")]
    [TestCase(".Leading, Asm", ".Leading", ".Leading", null, "Asm")]
    [TestCase("..Double, Asm", ".Double", ".Double", null, "Asm")]
    [TestCase("Ns..Double, Asm", "Ns..Double", ".Double", "Ns", "Asm")]
    [TestCase("...Triple, Asm", "...Triple", ".Triple", ".", "Asm")]
    [TestCase("Ns.Trailing., Asm", "Ns.Trailing.", "", "Ns.Trailing", "Asm")]
    [TestCase("*Star, Asm", @"\*Star", @"\*Star", null, "Asm")]
    [TestCase(@"\Back.Slash, Asm", @"\\Back.Slash", "Slash", @"\Back", "Asm")]
    public void Should_report_the_names_of_the_emitted_type(string registeredName, string fullName, string name, string @namespace, string assemblyName)
    {
        var type = NameOnlyType.Create(registeredName);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(type.FullName, Is.EqualTo(fullName));
            Assert.That(type.Name, Is.EqualTo(name));
            Assert.That(type.Namespace, Is.EqualTo(@namespace));
            Assert.That(type.AssemblyQualifiedName, Is.EqualTo($"{fullName}, {assemblyName}, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"));
            Assert.That(type.ToString(), Is.EqualTo(fullName));
            Assert.That(type.IsNested, Is.False);
            Assert.That(type.Attributes, Is.EqualTo(System.Reflection.TypeAttributes.Public));
        }
    }

    [TestCase("Ns.Outer+Inner, Contracts", "Ns.Outer+Inner", "Ns", "Ns.Outer")]
    [TestCase("Ns.Outer+Mid+Inner, Contracts, Version=3.0.0.0", "Ns.Outer+Mid+Inner", "Ns", "Ns.Outer+Mid")]
    [TestCase("Outer+Inner", "Outer+Inner", null, "Outer")]
    public void Should_report_nested_types_like_the_emitted_type(string registeredName, string fullName, string @namespace, string declaringTypeFullName)
    {
        var type = NameOnlyType.Create(registeredName);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(type.FullName, Is.EqualTo(fullName));
            Assert.That(type.Name, Is.EqualTo("Inner"));
            Assert.That(type.Namespace, Is.EqualTo(@namespace));
            Assert.That(type.IsNested, Is.True);
            Assert.That(type.DeclaringType?.FullName, Is.EqualTo(declaringTypeFullName));
            Assert.That(type.DeclaringType?.Namespace, Is.EqualTo(@namespace));
            Assert.That(type.Attributes, Is.EqualTo(System.Reflection.TypeAttributes.NestedPrivate));
            Assert.That(type.IsVisible, Is.False);
        }
    }

    [Test]
    public void Should_report_the_assembly_identity_of_the_emitted_type()
    {
        var assembly = NameOnlyType.Create("Messages.OrderPlaced, Contracts, Version=1.2.0.0, Culture=neutral, PublicKeyToken=30ad4fe6b2a6aeed").Assembly;
        var assemblyName = assembly.GetName();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(assembly.FullName, Is.EqualTo("Contracts, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"));
            Assert.That(assemblyName.Name, Is.EqualTo("Contracts"));
            Assert.That(assemblyName.Version, Is.EqualTo(new Version(0, 0, 0, 0)));
            Assert.That(assemblyName.CultureName, Is.Empty);
            Assert.That(assemblyName.GetPublicKeyToken(), Is.Empty);
            Assert.That(assembly.IsDynamic, Is.True);
            Assert.That(assembly, Is.EqualTo(NameOnlyType.Create("Messages.OrderShipped, Contracts, Version=2.0.0.0").Assembly));
            Assert.That(assembly, Is.Not.EqualTo(NameOnlyType.Create("Messages.OrderPlaced, OtherContracts").Assembly));
        }
    }

    [Test]
    public void Should_look_like_an_empty_class()
    {
        var type = NameOnlyType.Create("Messages.OrderPlaced, Contracts");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(type.BaseType, Is.EqualTo(typeof(object)));
            Assert.That(type.GetInterfaces(), Is.Empty);
            Assert.That(type.GetCustomAttributes(true), Is.Empty);
            Assert.That(type.GetCustomAttributesData(), Is.Empty);
            Assert.That(type.IsDefined(typeof(Attribute), true), Is.False);
            Assert.That(type.IsClass, Is.True);
            Assert.That(type.IsInterface, Is.False);
            Assert.That(type.IsAbstract, Is.False);
            Assert.That(type.IsGenericType, Is.False);
            Assert.That(type.IsSubclassOf(typeof(object)), Is.True);
            Assert.That(typeof(IComparable).IsAssignableFrom(type), Is.False);
        }
    }

    [Test]
    public void Should_be_equal_to_stand_ins_with_the_same_full_name_only()
    {
        var type = NameOnlyType.Create("Messages.OrderPlaced, Contracts");
        var sameName = NameOnlyType.Create("Messages.OrderPlaced, OtherContracts, Version=2.0.0.0");
        var otherName = NameOnlyType.Create("Messages.OrderShipped, Contracts");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(type == sameName, Is.True);
            Assert.That(type.Equals(sameName), Is.True);
            Assert.That(type.GetHashCode(), Is.EqualTo(sameName.GetHashCode()));
            Assert.That(type.IsAssignableFrom(sameName), Is.True);
            Assert.That(type == otherName, Is.False);
            Assert.That(type.IsAssignableFrom(otherName), Is.False);
        }
    }

    // Reporting object as the underlying system type would make typeof(object).Equals(standIn) true; see the ADR.
    [Test]
    public void Should_keep_equality_with_object_symmetric()
    {
        var type = NameOnlyType.Create("Messages.OrderPlaced, Contracts");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(type.UnderlyingSystemType, Is.SameAs(type));
            Assert.That(type == typeof(object), Is.False);
            Assert.That(typeof(object) == type, Is.False);
            Assert.That(type.Equals(typeof(object)), Is.False);
            Assert.That(typeof(object).Equals(type), Is.False);
            Assert.That(type.IsAssignableFrom(typeof(object)), Is.False);
        }
    }

    [Test]
    public void Should_work_as_a_key_next_to_object()
    {
        var type = NameOnlyType.Create("Messages.OrderPlaced, Contracts");
        var sameName = NameOnlyType.Create("Messages.OrderPlaced, Contracts");

        var dictionary = new Dictionary<Type, string> { [typeof(object)] = "object", [type] = "event" };
        var concurrentDictionary = new ConcurrentDictionary<Type, string>();
        concurrentDictionary[type] = "event";
        concurrentDictionary[typeof(object)] = "object";
        var set = new HashSet<Type> { type, typeof(object), sameName };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(dictionary, Has.Count.EqualTo(2));
            Assert.That(dictionary[sameName], Is.EqualTo("event"));
            Assert.That(dictionary[typeof(object)], Is.EqualTo("object"));
            Assert.That(concurrentDictionary, Has.Count.EqualTo(2));
            Assert.That(concurrentDictionary[sameName], Is.EqualTo("event"));
            Assert.That(set, Has.Count.EqualTo(2));
        }
    }

    [Test]
    public void Should_throw_instead_of_reporting_the_handle_or_module_of_object()
    {
        var type = NameOnlyType.Create("Messages.OrderPlaced, Contracts");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => type.TypeHandle, Throws.TypeOf<NotSupportedException>().With.Message.Contains("'Messages.OrderPlaced'"));
            Assert.That(() => type.Module, Throws.TypeOf<NotSupportedException>().With.Message.Contains("'Messages.OrderPlaced'"));
        }
    }

    [Test]
    public void Should_serialize_as_its_own_hierarchy()
    {
        var type = NameOnlyType.Create("Messages.OrderPlaced, Contracts, Version=1.2.0.0");

        var metadata = new MessageMetadata(type, [type]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(metadata.MessageType, Is.SameAs(type));
            Assert.That(metadata.MessageHierarchy, Is.EqualTo(new[] { type }));
            Assert.That(metadata.MessageHierarchySerialized, Is.EqualTo("Messages.OrderPlaced, Contracts, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"));
        }
    }
}
