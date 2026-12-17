#nullable enable

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using NServiceBus;
using NUnit.Framework;

[TestFixture]
public class CustomCheckRegistrarTests
{
    [TearDown]
    public void ResetSwitch() => AppContext.SetSwitch(AppContextSwitches.CustomCheckScanningSwitchName, true);

    [Test]
    public void Registers_scanned_custom_checks_when_scanning_is_enabled()
    {
        AppContext.SetSwitch(AppContextSwitches.CustomCheckScanningSwitchName, true);

        var registeredTypes = RegisterCustomChecks();

        Assert.That(registeredTypes, Does.Contain(typeof(ScannedCustomCheck)).And.Contain(typeof(AddedCustomCheck)));
        Assert.That(registeredTypes.Count(type => type == typeof(AddedCustomCheck)), Is.EqualTo(1), "A custom check that is added and scanned must be registered once.");
    }

    [Test]
    public void Registers_only_added_custom_checks_when_scanning_is_disabled()
    {
        AppContext.SetSwitch(AppContextSwitches.CustomCheckScanningSwitchName, false);

        var registeredTypes = RegisterCustomChecks();

        Assert.That(registeredTypes, Is.EqualTo(new[] { typeof(AddedCustomCheck) }));
    }

    static Type?[] RegisterCustomChecks()
    {
        var registrar = new CustomCheckRegistrar();
        registrar.Add<AddedCustomCheck>();

        var services = new ServiceCollection();
        registrar.Register(services);

        return [.. services.Where(descriptor => descriptor.ServiceType == typeof(ICustomCheck)).Select(descriptor => descriptor.ImplementationType)];
    }

    public sealed class AddedCustomCheck() : CustomCheck("Added", "Tests")
    {
        public override Task<CheckResult> PerformCheck(CancellationToken cancellationToken = default) => CheckResult.Pass;
    }

    public sealed class ScannedCustomCheck() : CustomCheck("Scanned", "Tests")
    {
        public override Task<CheckResult> PerformCheck(CancellationToken cancellationToken = default) => CheckResult.Pass;
    }
}
