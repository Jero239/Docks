using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Docks
{
    /// <summary>Juste après l'installation d'une version d'essai : sans réponse, par exemple si rien ne s'affiche, la version normale revient toute seule.</summary>
    class TrialCard : Card
    {
        const int Wait = 45; static TrialCard open;
        protected override bool Fades => true;
        protected override bool Slides => false;

        public static void Ask(DockWindow dock)
        {
            if (open != null) return; var a = dock.Screen.WorkingArea; open = new TrialCard(dock); open.Appear(a.Left + a.Width / 2, a.Top + a.Height / 3, () => open.MoveTo(a.Left + (a.Width + open.Across) / 2, a.Top + a.Height / 3));
        }

        TrialCard(DockWindow dock) : base("trial", "Version d'essai", new Thickness(20, 18, 20, 18))
        {
            int left = Wait; var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; var say = Ui.Text("", 13, false, "Fg2"); void Say() => say.Text = $"Retour à la version normale dans {left} s"; Say();
            async void Back() { clock.Stop(); Dismiss(true); await dock.Switch(false); }
            var no = Ui.Pill("Revenir", Back); AutomationProperties.SetAutomationId(no, "trial-back"); var yes = Ui.Pill("Garder", () => { clock.Stop(); Updater.Pending = false; Dismiss(true); }, "Accent"); AutomationProperties.SetAutomationId(yes, "trial-keep"); yes.Margin = new Thickness(8, 0, 0, 0);
            var title = Ui.Text("Tout s'affiche bien ?", 17, true); title.HorizontalAlignment = say.HorizontalAlignment = HorizontalAlignment.Center; say.Margin = new Thickness(0, 4, 0, 16);
            Body = Ui.Stack(title, say, new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { no, yes } }).With(s => s.Width = 270);
            clock.Tick += (s, e) => { if (--left <= 0) Back(); else Say(); }; clock.Start(); Closed += (s, e) => { clock.Stop(); open = null; };
        }
    }
}
