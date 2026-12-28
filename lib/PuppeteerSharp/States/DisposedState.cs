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

        // Disposing has already killed the process. A stop still waits for it to exit and for the
        // cleanup, so the profile is free to use once the stop completes.
        public override Task ExitAsync(LauncherBase launcher, TimeSpan timeout) =>
            launcher.CleanupCompletionSource.Task;

        public override Task KillAsync(LauncherBase p) => p.CleanupCompletionSource.Task;

        public override void Dispose(LauncherBase p)
        {
            // Nothing to do
        }
    }
}
