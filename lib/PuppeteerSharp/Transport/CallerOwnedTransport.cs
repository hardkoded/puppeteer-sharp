using System;
using System.Threading.Tasks;

namespace PuppeteerSharp.Transport
{
    /// <summary>
    /// Wraps <see cref="ConnectOptions.Transport"/> while puppeteer connects. As upstream, a failed
    /// connect leaves the transport of the caller open, and a browser which connected closes it.
    /// </summary>
    internal sealed class CallerOwnedTransport : IConnectionTransport
    {
        private readonly IConnectionTransport _transport;
        private readonly object _ownershipLock = new();
        private volatile bool _isAdopted;
        private bool _isDisposed;

        public CallerOwnedTransport(IConnectionTransport transport)
        {
            _transport = transport;
            _transport.MessageReceived += OnMessageReceived;
            _transport.Closed += OnClosed;
        }

        public event EventHandler<TransportClosedEventArgs> Closed;

        public event EventHandler<MessageReceivedEventArgs> MessageReceived;

        public bool IsClosed => _transport.IsClosed;

        public void StopReading()
        {
            if (_isAdopted)
            {
                _transport.StopReading();
            }
        }

        public Task SendAsync(byte[] message) => _transport.SendAsync(message);

        public void Dispose()
        {
            // The caller can use the transport again, so this connection must not stay subscribed.
            _transport.MessageReceived -= OnMessageReceived;
            _transport.Closed -= OnClosed;

            bool isAdopted;

            lock (_ownershipLock)
            {
                _isDisposed = true;
                isAdopted = _isAdopted;
            }

            if (isAdopted)
            {
                _transport.Dispose();
            }
        }

        // The connect succeeded, so closing the connection closes the transport from now on.
        internal void Adopt()
        {
            bool isDisposed;

            lock (_ownershipLock)
            {
                _isAdopted = true;
                isDisposed = _isDisposed;
            }

            // The browser was disconnected before the connect returned it.
            if (isDisposed)
            {
                _transport.Dispose();
            }
        }

        private void OnMessageReceived(object sender, MessageReceivedEventArgs e) =>
            MessageReceived?.Invoke(this, e);

        private void OnClosed(object sender, TransportClosedEventArgs e) => Closed?.Invoke(this, e);
    }
}
