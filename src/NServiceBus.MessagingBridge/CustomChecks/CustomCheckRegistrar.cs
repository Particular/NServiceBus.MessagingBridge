namespace NServiceBus;

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Hosting.Helpers;
using Microsoft.Extensions.DependencyInjection;

sealed class CustomCheckRegistrar
{
    public void Add<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TCustomCheck>()
        where TCustomCheck : class, ICustomCheck
    {
        if (registeredTypes.Add(typeof(TCustomCheck)))
        {
            registrations.Add(static services => services.AddTransient<ICustomCheck, TCustomCheck>());
        }
    }

    public void Register(IServiceCollection services)
    {
        foreach (var registration in registrations)
        {
            registration(services);
        }

        if (AppContextSwitches.IsCustomCheckScanningEnabled)
        {
            RegisterScannedTypes(services);
        }
    }

    [RequiresUnreferencedCode("Assembly scanning requires access to unreferenced code.")]
    void RegisterScannedTypes(IServiceCollection services)
    {
        var customChecks = new AssemblyScanner()
            .GetScannableAssemblies()
            .Types
            .Where(type =>
                (type.IsAssignableFrom(typeof(ICustomCheck)) || type.IsSubclassOf(typeof(CustomCheck)))
                && !type.Name.Equals("ICustomCheck")
                && !type.Name.Equals("CustomCheck"));

        foreach (var customCheck in customChecks)
        {
            if (!registeredTypes.Contains(customCheck))
            {
                services.AddTransient(typeof(ICustomCheck), customCheck);
            }
        }
    }

    readonly HashSet<Type> registeredTypes = [];
    readonly List<Action<IServiceCollection>> registrations = [];
}
