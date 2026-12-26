using System;
using System.Threading.Tasks;

namespace PuppeteerSharp.States
{
    internal class InitialState(StateManager stateManager) : State(stateManager)
    {
        public override Task StartAsync(LauncherBase p) =>
            StateManager.Starting.EnterFromAsync(p, this, TimeSpan.Zero);

        public override Task ExitAsync(LauncherBase launcher, TimeSpan timeout) =>
            TryExitUnstarted(launcher)
                ? Task.CompletedTask
                : StateManager.CurrentState.ExitAsync(launcher, timeout);

        public override Task KillAsync(LauncherBase p) =>
            TryExitUnstarted(p) ? Task.CompletedTask : StateManager.CurrentState.KillAsync(p);

        public override Task WaitForExitAsync(LauncherBase p) =>
            Task.FromException(new InvalidOperationException("wait for exit"));

        // Fails when a start won the race, so the stop goes to the current state instead.
        private bool TryExitUnstarted(LauncherBase p)
        {
            if (!StateManager.TryEnter(p, this, StateManager.Exited))
            {
                return false;
            }

            p.OnExit();
            return true;
        }
    }
}
