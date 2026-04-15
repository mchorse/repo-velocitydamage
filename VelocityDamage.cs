using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using System;
using UnityEngine;

namespace VelocityDamage;

[BepInPlugin("McHorse.VelocityDamage", "VelocityDamage", "1.0")]
public class VelocityDamage : BaseUnityPlugin
{
    private const string DefaultFormula = "d * (1 + (v / 4) ^ 0.5)";
    private const string DefaultTumbleEnemyFormula = "d * (1 + (v / 4) ^ 0.5)";
    
    internal static VelocityDamage Instance { get; private set; } = null!;
    internal new static ManualLogSource Logger => Instance._logger;
    private ManualLogSource _logger => base.Logger;
    internal Harmony? Harmony { get; set; }
    
    private ConfigEntry<string>? _damageFormulaConfig;
    private ConfigEntry<string>? _tumbleEnemyDamageFormulaConfig;
    private ConfigEntry<bool>? _debugDamageTestsConfig;
    
    private FormulaEngine? _formulaEngine;
    private FormulaEngine? _tumbleEnemyFormulaEngine;

    private void Awake()
    {
        Instance = this;
        
        this.gameObject.transform.parent = null;
        this.gameObject.hideFlags = HideFlags.HideAndDontSave;

        _damageFormulaConfig = Config.Bind("Damage", "Collision damage", DefaultFormula, "Formula variables: d/damage, v/velocity, l/level (current level number, 1-based). Supported operators: +, -, *, /, % (modulo), ^ (power), and parentheses.");
        _damageFormulaConfig.SettingChanged += OnDamageFormulaChanged;
        _tumbleEnemyDamageFormulaConfig = Config.Bind("Damage", "Tumble damage", DefaultTumbleEnemyFormula, "Formula used when a tumbling player damages an enemy. Variables: d/damage, v/velocity, l/level (current level number, 1-based). Supported operators: +, -, *, /, % (modulo), ^ (power), and parentheses.");
        _tumbleEnemyDamageFormulaConfig.SettingChanged += OnTumbleEnemyDamageFormulaChanged;
        _debugDamageTestsConfig = Config.Bind("Damage", "Debug", false, "Enable FormulaEngine startup self-tests logging.");

        _formulaEngine = CreateFormulaEngine();
        _tumbleEnemyFormulaEngine = CreateFormulaEngine();

        ReloadFormulaEngine(_damageFormulaConfig.Value, isRuntimeChange: false);
        ReloadTumbleEnemyFormulaEngine(_tumbleEnemyDamageFormulaConfig.Value, isRuntimeChange: false);

        if (_debugDamageTestsConfig?.Value == true)
        {
            FormulaEngineSelfTests.Run(Logger);
        }

        Patch();

        Logger.LogInfo($"{Info.Metadata.GUID} v{Info.Metadata.Version} has loaded!");
    }

    internal void Patch()
    {
        Harmony ??= new Harmony(Info.Metadata.GUID);
        Harmony.PatchAll();
    }

    internal void Unpatch()
    {
        Harmony?.UnpatchSelf();
    }

    private void OnDestroy()
    {
        if (_damageFormulaConfig is not null)
        {
            _damageFormulaConfig.SettingChanged -= OnDamageFormulaChanged;
        }
        if (_tumbleEnemyDamageFormulaConfig is not null)
        {
            _tumbleEnemyDamageFormulaConfig.SettingChanged -= OnTumbleEnemyDamageFormulaChanged;
        }
    }

    private void OnDamageFormulaChanged(object sender, EventArgs e)
    {
        if (_damageFormulaConfig is null)
        {
            return;
        }

        ReloadFormulaEngine(_damageFormulaConfig.Value, isRuntimeChange: true);
    }

    private void OnTumbleEnemyDamageFormulaChanged(object sender, EventArgs e)
    {
        if (_tumbleEnemyDamageFormulaConfig is null)
        {
            return;
        }

        ReloadTumbleEnemyFormulaEngine(_tumbleEnemyDamageFormulaConfig.Value, isRuntimeChange: true);
    }

    private FormulaEngine CreateFormulaEngine()
    {
        var engine = new FormulaEngine();
        engine.RegisterVariable("d");
        engine.RegisterVariable("damage");
        engine.RegisterVariable("v");
        engine.RegisterVariable("velocity");
        engine.RegisterVariable("l");
        engine.RegisterVariable("level");
        return engine;
    }

    private void ReloadFormulaEngine(string formulaText, bool isRuntimeChange)
    {
        string? parseError = null;

        if (_formulaEngine is not null && _formulaEngine.TryParse(formulaText, out parseError))
        {
            Logger.LogInfo($"Damage formula {(isRuntimeChange ? "updated" : "loaded")}: {formulaText}");
            
            return;
        }

        if (isRuntimeChange)
        {
            Logger.LogWarning($"Rejected invalid runtime formula '{formulaText}'. Keeping previous formula. Error: {parseError}");
            
            return;
        }

        Logger.LogWarning($"Invalid startup formula '{formulaText}'. Using default '{DefaultFormula}'. Error: {parseError}");

        _formulaEngine?.TryParse(DefaultFormula, out _);
    }

    private void ReloadTumbleEnemyFormulaEngine(string formulaText, bool isRuntimeChange)
    {
        string? parseError = null;
        if (_tumbleEnemyFormulaEngine is not null && _tumbleEnemyFormulaEngine.TryParse(formulaText, out parseError))
        {
            Logger.LogInfo($"Tumble-enemy formula {(isRuntimeChange ? "updated" : "loaded")}: {formulaText}");
            return;
        }

        if (isRuntimeChange)
        {
            Logger.LogWarning($"Rejected invalid runtime tumble-enemy formula '{formulaText}'. Keeping previous formula. Error: {parseError}");
            return;
        }

        Logger.LogWarning($"Invalid startup tumble-enemy formula '{formulaText}'. Using default '{DefaultTumbleEnemyFormula}'. Error: {parseError}");
        _tumbleEnemyFormulaEngine?.TryParse(DefaultTumbleEnemyFormula, out _);
    }

    internal int ScaleCollisionDamage(int baseDamage, float velocityDistance)
    {
        float currentLevel = SemiFunc.RunGetLevelsCompleted() + 1;

        if (_formulaEngine is null)
        {
            return Mathf.RoundToInt(baseDamage * (1f + Mathf.Sqrt(velocityDistance / 4f)));
        }

        _formulaEngine.SetVariableValue("d", baseDamage);
        _formulaEngine.SetVariableValue("damage", baseDamage);
        _formulaEngine.SetVariableValue("v", velocityDistance);
        _formulaEngine.SetVariableValue("velocity", velocityDistance);
        _formulaEngine.SetVariableValue("l", currentLevel);
        _formulaEngine.SetVariableValue("level", currentLevel);

        if (!_formulaEngine.TryEvaluate(out float value, out string? error))
        {
            Logger.LogWarning($"Failed to evaluate formula. Falling back to default. Error: {error}");
            
            return Mathf.RoundToInt(baseDamage * (1f + Mathf.Sqrt(velocityDistance / 4f)));
        }

        return Mathf.RoundToInt(value);
    }

    internal int ScaleTumblingPlayerEnemyDamage(int baseDamage, float velocityDistance)
    {
        float currentLevel = SemiFunc.RunGetLevelsCompleted() + 1;

        if (_tumbleEnemyFormulaEngine is null)
        {
            return Mathf.RoundToInt(baseDamage * (1f + Mathf.Sqrt(velocityDistance / 4f)));
        }

        _tumbleEnemyFormulaEngine.SetVariableValue("d", baseDamage);
        _tumbleEnemyFormulaEngine.SetVariableValue("damage", baseDamage);
        _tumbleEnemyFormulaEngine.SetVariableValue("v", velocityDistance);
        _tumbleEnemyFormulaEngine.SetVariableValue("velocity", velocityDistance);
        _tumbleEnemyFormulaEngine.SetVariableValue("l", currentLevel);
        _tumbleEnemyFormulaEngine.SetVariableValue("level", currentLevel);

        if (!_tumbleEnemyFormulaEngine.TryEvaluate(out float value, out string? error))
        {
            Logger.LogWarning($"Failed to evaluate tumble-enemy formula. Falling back to default. Error: {error}");

            return Mathf.RoundToInt(baseDamage * (1f + Mathf.Sqrt(velocityDistance / 4f)));
        }

        return Mathf.RoundToInt(value);
    }
}