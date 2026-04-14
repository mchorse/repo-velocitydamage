using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace VelocityDamage;

[BepInPlugin("McHorse.VelocityDamage", "VelocityDamage", "1.0")]
public class VelocityDamage : BaseUnityPlugin
{
    private const string DefaultFormula = "d * (1 + v / 3)";
    
    internal static VelocityDamage Instance { get; private set; } = null!;
    internal new static ManualLogSource Logger => Instance._logger;
    private ManualLogSource _logger => base.Logger;
    internal Harmony? Harmony { get; set; }
    
    private ConfigEntry<string>? _damageFormulaConfig;
    
    private FormulaEngine? _formulaEngine;

    private void Awake()
    {
        Instance = this;
        
        this.gameObject.transform.parent = null;
        this.gameObject.hideFlags = HideFlags.HideAndDontSave;

        _damageFormulaConfig = Config.Bind("Damage", "Formula", DefaultFormula, "Formula variables: d/damage, v/velocity, l/level (current level number, 1-based). Supported operators: +, -, *, /, % (modulo), ^ (power), and parentheses.");
        _damageFormulaConfig.SettingChanged += OnDamageFormulaChanged;
        
        ReloadFormulaEngine(_damageFormulaConfig.Value, isRuntimeChange: false);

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
    }

    private void OnDamageFormulaChanged(object sender, EventArgs e)
    {
        if (_damageFormulaConfig is null)
        {
            return;
        }

        ReloadFormulaEngine(_damageFormulaConfig.Value, isRuntimeChange: true);
    }

    private void ReloadFormulaEngine(string formulaText, bool isRuntimeChange)
    {
        if (FormulaEngine.TryCreate(formulaText, out FormulaEngine? parsedEngine, out string? parseError))
        {
            _formulaEngine = parsedEngine;

            Logger.LogInfo($"Damage formula {(isRuntimeChange ? "updated" : "loaded")}: {formulaText}");
            
            return;
        }

        if (isRuntimeChange)
        {
            Logger.LogWarning($"Rejected invalid runtime formula '{formulaText}'. Keeping previous formula. Error: {parseError}");
            
            return;
        }

        Logger.LogWarning($"Invalid startup formula '{formulaText}'. Using default '{DefaultFormula}'. Error: {parseError}");
        
        _formulaEngine = FormulaEngine.FromKnownValid(DefaultFormula);
    }

    internal int ScaleCollisionDamage(int baseDamage, float velocityDistance)
    {
        float currentLevel = SemiFunc.RunGetLevelsCompleted() + 1;

        if (_formulaEngine is null)
        {
            return Mathf.RoundToInt(baseDamage * (1f + (velocityDistance / 3f)));
        }

        var variables = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
        {
            ["d"] = baseDamage,
            ["damage"] = baseDamage,
            ["v"] = velocityDistance,
            ["velocity"] = velocityDistance,
            ["l"] = currentLevel,
            ["level"] = currentLevel
        };

        if (!_formulaEngine.TryEvaluate(variables, out float value, out string? error))
        {
            Logger.LogWarning($"Failed to evaluate formula. Falling back to default. Error: {error}");
            return Mathf.RoundToInt(baseDamage * (1f + (velocityDistance / 3f)));
        }

        return Mathf.RoundToInt(value);
    }
}