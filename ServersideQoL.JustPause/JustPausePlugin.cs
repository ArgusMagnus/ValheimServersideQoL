using BepInEx.Configuration;
using HarmonyLib;

namespace ServersideQoL.JustPause;

partial class JustPausePlugin : ServersideQoLPluginBase<JustPausePlugin, Config>
{
  internal static Harmony HarmonyInstance { get; } = new(PluginGuid);

  protected override Config CreateConfigSingleton(ConfigFile configFile, Logger logger) => new(configFile, logger);

  protected override void RegisterProcessors(IProcessorCollection processors) => processors
    .Add<PauseProcessor>();
}
