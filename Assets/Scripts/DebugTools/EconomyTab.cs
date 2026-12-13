#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using PTL.Framework;
using PTL.Framework.Services;

namespace DebugTools
{
    /// <summary>Currency balances (Coins persist, Gems are run-scoped) and the run's score.</summary>
    public class EconomyTab : DebugTab
    {
        public override string Title => "Economy";

        private static readonly int[] Steps = { 10, 100, 1000 };
        private static readonly CurrencyType[] Currencies = (CurrencyType[])Enum.GetValues(typeof(CurrencyType));

        private readonly Dictionary<CurrencyType, string> _inputs = new();

        public override void Draw(DebugPanel ui)
        {
            IEconomyService economy = ServiceLocator.GetEconomyService();
            if (economy == null)
            {
                ui.Label("Economy service not available (start from the Bootstrap scene).");
                return;
            }

            foreach (CurrencyType currency in Currencies)
                DrawCurrency(ui, economy, currency);

            DrawScore(ui);
        }

        private void DrawCurrency(DebugPanel ui, IEconomyService economy, CurrencyType currency)
        {
            int balance = economy.GetBalance(currency);
            ui.Header($"{currency}: {balance:N0}");
            if (currency == CurrencyType.Gems)
                ui.Hint("Run-scoped: reset to 0 when a run starts.");

            ui.BeginRow();
            for (int i = Steps.Length - 1; i >= 0; i--)
                if (ui.Button($"-{Steps[i]}", balance > 0))
                    economy.SetBalance(currency, balance - Steps[i]);
            ui.EndRow();
            ui.BeginRow();
            foreach (int step in Steps)
                if (ui.Button($"+{step}"))
                    economy.SetBalance(currency, balance + step);
            ui.EndRow();

            _inputs.TryGetValue(currency, out string input);
            ui.BeginRow();
            _inputs[currency] = ui.TextField(input, 140f);
            if (ui.Button("Set"))
            {
                if (int.TryParse(_inputs[currency], out int value))
                {
                    economy.SetBalance(currency, value);
                    ui.Notify($"{currency} set to {Math.Max(0, value):N0}.");
                }
                else
                {
                    ui.Notify("Enter a whole number.");
                }
            }
            if (ui.Button("Zero", balance > 0))
                economy.SetBalance(currency, 0);
            ui.EndRow();
        }

        private static void DrawScore(DebugPanel ui)
        {
            IRunStatsService stats = ServiceLocator.GetRunStatsService();
            if (stats == null || !stats.IsRunActive)
                return;

            ui.Header($"Run score: {stats.Score:N0}");
            ui.Hint("Converted to coins at run end.");
            ui.BeginRow();
            foreach (int step in Steps)
                if (ui.Button($"+{step}"))
                    stats.AddScore(step);
            ui.EndRow();
        }
    }
}
#endif
