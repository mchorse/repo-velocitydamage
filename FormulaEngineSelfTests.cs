using BepInEx.Logging;
using System;

namespace VelocityDamage;

internal static class FormulaEngineSelfTests
{
    private const float Epsilon = 0.0001f;

    internal static void Run(ManualLogSource logger)
    {
        int passed = 0;
        int failed = 0;

        Execute(logger, "PEDMAS", "2 + 3 * 4 - 8 / 2", 10f, null, ref passed, ref failed);
        Execute(logger, "Variables", "d + v * l", 16f, engine =>
        {
            engine.SetVariableValue("d", 4f);
            engine.SetVariableValue("v", 3f);
            engine.SetVariableValue("l", 4f);
        }, ref passed, ref failed);
        Execute(logger, "Negation (parenthesis)", "-(2 + 3)", -5f, null, ref passed, ref failed);
        Execute(logger, "Negation (variable)", "-d", -7f, engine => engine.SetVariableValue("d", 7f), ref passed, ref failed);
        Execute(logger, "Negation (constant)", "-2 + 5", 3f, null, ref passed, ref failed);
        Execute(logger, "Parenthesis", "(2 + 3) * (4 - 1)", 15f, null, ref passed, ref failed);

        logger.LogInfo($"FormulaEngine tests complete. Passed: {passed}, Failed: {failed}");
    }

    private static void Execute(
        ManualLogSource logger,
        string name,
        string expression,
        float expected,
        Action<FormulaEngine>? setupVariables,
        ref int passed,
        ref int failed)
    {
        var engine = CreateTestEngine();
        if (!engine.TryParse(expression, out string? parseError))
        {
            failed++;
            logger.LogError($"[FormulaEngine Test] {name} FAILED: parse error: {parseError}");
            return;
        }

        setupVariables?.Invoke(engine);

        if (!engine.TryEvaluate(out float value, out string? evalError))
        {
            failed++;
            logger.LogError($"[FormulaEngine Test] {name} FAILED: eval error: {evalError}");
            return;
        }

        if (Math.Abs(value - expected) <= Epsilon)
        {
            passed++;
            logger.LogInfo($"[FormulaEngine Test] {name} PASSED: expected={expected}, actual={value}");
            return;
        }

        failed++;
        logger.LogError($"[FormulaEngine Test] {name} FAILED: expected={expected}, actual={value}");
    }

    private static FormulaEngine CreateTestEngine()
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
}
