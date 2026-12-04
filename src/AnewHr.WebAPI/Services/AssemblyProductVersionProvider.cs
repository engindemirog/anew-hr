using System.Reflection;
using AnewHr.Application.Common.Services;

namespace AnewHr.WebAPI.Services;

public sealed class AssemblyProductVersionProvider : IProductVersionProvider
{
    public string Version { get; } =
        typeof(AssemblyProductVersionProvider).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
}
