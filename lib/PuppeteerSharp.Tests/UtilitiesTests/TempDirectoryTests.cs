using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using PuppeteerSharp.Helpers;

namespace PuppeteerSharp.Tests.UtilitiesTests
{
    public class TempDirectoryTests
    {
        [Test]
        public async Task GivesUpAndLogsWhenTheDirectoryCannotBeRemoved()
        {
            var logger = new ErrorLogger();
            var error = new IOException("busy");
            var attempts = 0;
            using var directory = new TempDirectory();
            directory.Logger = logger;
            directory.DeleteDirectory = _ =>
            {
                attempts++;
                throw error;
            };

            await directory.DeleteAsync();

            Assert.That(attempts, Is.EqualTo(11));
            Assert.That(logger.Errors, Is.EqualTo(new[] { error }));
            directory.DeleteDirectory = path => Directory.Delete(path, true);
        }

        [Test]
        public async Task DoesNotFailWhenTheLoggerThrows()
        {
            using var directory = new TempDirectory();
            directory.Logger = new ErrorLogger { Throws = true };
            directory.DeleteDirectory = _ => throw new InvalidOperationException("not retried");

            await directory.DeleteAsync();

            directory.DeleteDirectory = path => Directory.Delete(path, true);
        }

        private sealed class ErrorLogger : ILogger
        {
            public bool Throws { get; init; }

            public List<Exception> Errors { get; } = [];

            public IDisposable BeginScope<TState>(TState state) => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception exception,
                Func<TState, Exception, string> formatter
            )
            {
                if (Throws)
                {
                    throw new InvalidOperationException("logger failed");
                }

                if (logLevel == LogLevel.Error)
                {
                    Errors.Add(exception);
                }
            }
        }
    }
}
