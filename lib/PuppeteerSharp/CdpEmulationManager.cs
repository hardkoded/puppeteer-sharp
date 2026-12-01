using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Media;

namespace PuppeteerSharp
{
    internal class CdpEmulationManager(ICDPSession client)
    {
        private readonly ConcurrentSet<CDPSession> _secondaryClients = [];
        private readonly ILogger _logger = client.LoggerFactory.CreateLogger<CdpEmulationManager>();
        private readonly object _mediaLock = new();
        private ICDPSession _client = client;
        private bool _emulatingMobile;
        private bool _hasTouch;
        private ViewPortOptions _viewport;
        private MediaType _mediaType = MediaType.None;
        private MediaFeatureValue[] _mediaFeatures;

        public bool JavascriptEnabled { get; private set; } = true;

        internal void UpdateClient(CDPSession client)
        {
            _client = client;
            _secondaryClients.Remove(client);
        }

        internal async Task RegisterSpeculativeSessionAsync(CDPSession client)
        {
            _secondaryClients.Add(client);
            await ApplyViewportAsync(client).ConfigureAwait(false);
            client.Disconnected += (_, _) => _secondaryClients.Remove(client);
        }

        internal async Task EmulateTimezoneAsync(string timezoneId)
        {
            try
            {
                await _client
                    .SendAsync(
                        "Emulation.setTimezoneOverride",
                        new EmulateTimezoneRequest { TimezoneId = timezoneId ?? string.Empty }
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex.Message.Contains("Invalid timezone"))
            {
                throw new PuppeteerException($"Invalid timezone ID: {timezoneId}");
            }
        }

        internal Task EmulateVisionDeficiencyAsync(VisionDeficiency type) =>
            _client.SendAsync(
                "Emulation.setEmulatedVisionDeficiency",
                new EmulationSetEmulatedVisionDeficiencyRequest { Type = type }
            );

        internal Task EmulateCPUThrottlingAsync(decimal? factor = null)
        {
            if (factor is < 1)
            {
                throw new ArgumentException(
                    "Throttling rate should be greater or equal to 1",
                    nameof(factor)
                );
            }

            return _client.SendAsync(
                "Emulation.setCPUThrottlingRate",
                new EmulationSetCPUThrottlingRateRequest { Rate = factor ?? 1 }
            );
        }

        internal async Task EmulateIdleStateAsync(EmulateIdleOverrides overrides = null)
        {
            if (overrides != null)
            {
                await _client
                    .SendAsync(
                        "Emulation.setIdleOverride",
                        new EmulationSetIdleOverrideRequest
                        {
                            IsUserActive = overrides.IsUserActive,
                            IsScreenUnlocked = overrides.IsScreenUnlocked,
                        }
                    )
                    .ConfigureAwait(false);
            }
            else
            {
                await _client.SendAsync("Emulation.clearIdleOverride").ConfigureAwait(false);
            }
        }

        internal async Task<bool> EmulateViewportAsync(ViewPortOptions viewport)
        {
            if (viewport == null && _viewport == null)
            {
                return false;
            }

            _viewport = viewport;

            await ApplyViewportAsync(_client).ConfigureAwait(false);

            var mobile = viewport?.IsMobile ?? false;
            var hasTouch = viewport?.HasTouch ?? false;
            var reloadNeeded = _emulatingMobile != mobile || _hasTouch != hasTouch;
            _emulatingMobile = mobile;
            _hasTouch = hasTouch;

            if (!reloadNeeded)
            {
                // If the page will be reloaded, no need to adjust secondary clients.
                await Task.WhenAll(_secondaryClients.Select(ApplyViewportAsync))
                    .ConfigureAwait(false);
            }

            return reloadNeeded;
        }

        internal Task EmulateLocaleAsync(string locale) =>
            _client.SendAsync(
                "Emulation.setLocaleOverride",
                new EmulationSetLocaleOverrideRequest { Locale = locale }
            );

        internal Task EmulateMediaTypeAsync(MediaType type)
        {
            if (!Enum.IsDefined(typeof(MediaType), type))
            {
                throw new ArgumentException($"Unsupported media type: {type}", nameof(type));
            }

            // The lock sends requests in the order their payloads were built, so the last one
            // sent always has the latest type and features.
            lock (_mediaLock)
            {
                _mediaType = type;
                return EmulateMediaAsync();
            }
        }

        internal Task EmulateMediaFeaturesAsync(IEnumerable<MediaFeatureValue> features)
        {
            var mediaFeatures = features?.ToArray();

            foreach (var mediaFeature in mediaFeatures ?? [])
            {
                if (
                    mediaFeature == null
                    || !Enum.IsDefined(typeof(MediaFeature), mediaFeature.MediaFeature)
                )
                {
                    var name = mediaFeature?.MediaFeature.ToString() ?? "null";
                    throw new ArgumentException(
                        $"Unsupported media feature: {name}",
                        nameof(features)
                    );
                }

                if (mediaFeature.Value == null)
                {
                    throw new ArgumentException(
                        $"Missing value for media feature: {mediaFeature.MediaFeature}",
                        nameof(features)
                    );
                }
            }

            lock (_mediaLock)
            {
                _mediaFeatures = mediaFeatures;
                return EmulateMediaAsync();
            }
        }

        internal Task SetGeolocationAsync(GeolocationOption options)
        {
            if (options == null)
            {
                return _client.SendAsync("Emulation.clearGeolocationOverride");
            }

            if (options.Longitude < -180 || options.Longitude > 180)
            {
                throw new ArgumentException(
                    $"Invalid longitude '{options.Longitude}': precondition - 180 <= LONGITUDE <= 180 failed."
                );
            }

            if (options.Latitude < -90 || options.Latitude > 90)
            {
                throw new ArgumentException(
                    $"Invalid latitude '{options.Latitude}': precondition - 90 <= LATITUDE <= 90 failed."
                );
            }

            if (options.Accuracy < 0)
            {
                throw new ArgumentException(
                    $"Invalid accuracy '{options.Accuracy}': precondition 0 <= ACCURACY failed."
                );
            }

            return _client.SendAsync("Emulation.setGeolocationOverride", options);
        }

        internal Task ResetDefaultBackgroundColorAsync() =>
            _client.SendAsync("Emulation.setDefaultBackgroundColorOverride");

        internal Task SetTransparentBackgroundColorAsync() =>
            _client.SendAsync(
                "Emulation.setDefaultBackgroundColorOverride",
                new EmulationSetDefaultBackgroundColorOverrideRequest
                {
                    Color = new EmulationSetDefaultBackgroundColorOverrideColor
                    {
                        R = 0,
                        G = 0,
                        B = 0,
                        A = 0,
                    },
                }
            );

        internal Task EmulateFocusAsync(bool enabled) =>
            _client.SendAsync(
                "Emulation.setFocusEmulationEnabled",
                new EmulationSetFocusEmulationEnabledRequest { Enabled = enabled }
            );

        internal Task SetJavaScriptEnabledAsync(bool enabled)
        {
            if (enabled == JavascriptEnabled)
            {
                return Task.CompletedTask;
            }

            JavascriptEnabled = enabled;
            return _client.SendAsync(
                "Emulation.setScriptExecutionDisabled",
                new EmulationSetScriptExecutionDisabledRequest { Value = !enabled }
            );
        }

        private async Task ApplyViewportAsync(ICDPSession client)
        {
            var viewport = _viewport;
            if (viewport == null)
            {
                try
                {
                    await Task.WhenAll([
                            client.SendAsync("Emulation.clearDeviceMetricsOverride"),
                            client.SendAsync(
                                "Emulation.setTouchEmulationEnabled",
                                new EmulationSetTouchEmulationEnabledRequest { Enabled = false }
                            ),
                        ])
                        .ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.ErrorMessage(ex.Message);
                }

                return;
            }

            var mobile = viewport.IsMobile;
            var width = viewport.Width;
            var height = viewport.Height;
            var deviceScaleFactor = viewport.DeviceScaleFactor;
            var screenOrientation = viewport.IsLandscape
                ? new ScreenOrientation
                {
                    Angle = 90,
                    Type = ScreenOrientationType.LandscapePrimary,
                }
                : new ScreenOrientation { Angle = 0, Type = ScreenOrientationType.PortraitPrimary };
            var hasTouch = viewport.HasTouch;

            await Task.WhenAll([
                    client
                        .SendAsync(
                            "Emulation.setDeviceMetricsOverride",
                            new EmulationSetDeviceMetricsOverrideRequest
                            {
                                Mobile = mobile,
                                Width = width,
                                Height = height,
                                DeviceScaleFactor = deviceScaleFactor,
                                ScreenOrientation = screenOrientation,
                            }
                        )
                        .ContinueWith(
                            task =>
                            {
                                if (!task.IsFaulted)
                                {
                                    return task;
                                }

                                var exception = task.Exception!.GetBaseException();
                                if (
                                    exception.Message.Contains(
                                        "Target does not support metrics override"
                                    )
                                )
                                {
                                    _logger.ErrorMessage(exception.Message);
                                    return Task.CompletedTask;
                                }

                                return task;
                            },
                            TaskScheduler.Default
                        )
                        .Unwrap(),
                    client.SendAsync(
                        "Emulation.setTouchEmulationEnabled",
                        new EmulationSetTouchEmulationEnabledRequest { Enabled = hasTouch }
                    ),
                ])
                .ConfigureAwait(false);
        }

        // `Emulation.setEmulatedMedia` resets the media type or the features
        // when they are omitted, so always send both.
        private Task EmulateMediaAsync() =>
            _client.SendAsync(
                "Emulation.setEmulatedMedia",
                new EmulationSetEmulatedMediaRequest
                {
                    Media = _mediaType,
                    Features = _mediaFeatures,
                }
            );
    }
}
