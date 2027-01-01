using BepInEx.Configuration;

namespace ServersideQoL.JustPause;

public sealed class Config(ConfigFile cfg, Logger logger) : ConfigBase<Config>(cfg, logger)
{
  public override ConfigEntry<bool> Enabled { get; } = BindEx(cfg, true,
    "Enables/disables the entire mod");
  public ConfigEntry<float> PauseDelay { get; } = BindEx(cfg, 3.0f,
    "Delay before pausing, in seconds");

  public YamlConfigEntry<LocalizationConfig> Localization { get; } = BindYaml<LocalizationConfig>(cfg);

  public sealed class LocalizationConfig
  {
    string PausingIn { get; init; } = "Pausing in {0:F0} seconds";
    public string FormatPauseIn(float seconds) => string.Format(PausingIn, seconds);

    public string Paused { get; init; } = "Paused";
  }
}
