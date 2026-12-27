using System;
using System.Threading.Tasks;

namespace PuppeteerSharp.States
{
    internal class DisposedState(StateManager stateManager) : State(stateManager)
    {
        public override Task EnterFromAsync(
            LauncherBase launcher,
            State fromState,
            TimeSpan timeout
        )
        {
            while (!StateManager.TryEnter(launcher, fromState, this))
            {
                fromState = StateManager.CurrentState;
                if (fromState == this)
                {
                    return Task.CompletedTask;
                }
            }

            // The exited state has already cleaned up.
            if (fromState == StateManager.Exited)
            {
                return Task.CompletedTask;
            }

            // There is no process, so this cleans up as exiting an unstarted launcher does. That
            // includes restoring the preferences of a Firefox profile.
            if (fromState == StateManager.Initial)
            {
                launcher.OnExit();
                return Task.CompletedTask;
            }

            // Fails a pending start.
            launcher.StartCompletionSource.TrySetException(
                new ObjectDisposedException(launcher.ToString())
            );

            Kill(launcher);

            if (launcher.TempUserDataDir is { } tempUserDataDir)
            {
                tempUserDataDir
                    .DeleteAsync()
                    .ContinueWith(
                        t =>
                            launcher.ExitCompletionSource.TrySetException(
                                new ObjectDisposedException(launcher.ToString())
                            ),
                        TaskScheduler.Default
                    );
            }
            else
            {
                launcher.ExitCompletionSource.TrySetException(
                    new ObjectDisposedException(launcher.ToString())
                );
            }

            return Task.CompletedTask;
        }

        public override Task StartAsync(LauncherBase p) =>
            throw new ObjectDisposedException(p.ToString());

        // Disposing has already stopped the process, so there is nothing left to stop.
        public override Task ExitAsync(LauncherBase launcher, TimeSpan timeout) =>
            Task.CompletedTask;

        public override Task KillAsync(LauncherBase p) => Task.CompletedTask;

        public override void Dispose(LauncherBase p)
        {
            // Nothing to do
        }
    }
}
