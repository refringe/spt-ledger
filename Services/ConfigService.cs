using System.Reflection;
using Ledger.Models;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Server;

namespace Ledger.Services;

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.Preload + 1)]
public class ConfigService(ISptLogger<ConfigService> logger, ModHelper modHelper) : IOnLoad
{
    public ModConfig Config { get; private set; } = new();

    public string ModPath => modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        ReloadFromDisk();
        return Task.CompletedTask;
    }

    /// <summary>Reloads the configuration from disk, keeping the current config if the file cannot be read.</summary>
    public void ReloadFromDisk()
    {
        try
        {
            var json = File.ReadAllText(Path.Combine(ModPath, "config.json"));
            Config = ModConfig.FromJson(json);
        }
        catch (Exception ex)
        {
            logger.Error($"[Ledger] Failed to load config: {ex.Message}");
        }
    }

    /// <summary>Saves the current in-memory config to disk.</summary>
    public async Task SaveAsync()
    {
        try
        {
            Config.Normalize();
            await File.WriteAllTextAsync(Path.Combine(ModPath, "config.json"), Config.ToJson());
            logger.Success("[Ledger] Configuration saved via web UI.");
        }
        catch (Exception ex)
        {
            logger.Error($"[Ledger] Failed to save config: {ex.Message}");
            throw;
        }
    }
}
