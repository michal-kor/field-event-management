using FieldEvents.Agent.Configuration;
using Microsoft.Extensions.Options;

namespace FieldEvents.Agent.Sources;

public interface ISourceRegistry
{
    SourceOptions? Find(string sourceId);
}

/// <summary>Reads sources from configuration through IOptionsMonitor, so edits to appsettings apply without restart.</summary>
internal sealed class ConfigurationSourceRegistry(IOptionsMonitor<AgentOptions> options) : ISourceRegistry
{
    public SourceOptions? Find(string sourceId) =>
        options.CurrentValue.Sources.FirstOrDefault(s => string.Equals(s.Id, sourceId, StringComparison.OrdinalIgnoreCase));
}
