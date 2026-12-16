using CoinW.Net.Clients.MessageHandlers;
using CoinW.Net.Enums;
using CoinW.Net.Interfaces.Clients.FuturesApi;
using CoinW.Net.Objects.Internal;
using CoinW.Net.Objects.Models;
using CoinW.Net.Objects.Options;
using CoinW.Net.Objects.Sockets;
using CoinW.Net.Objects.Sockets.Subscriptions;
using CryptoExchange.Net;
using CryptoExchange.Net.Authentication;
using CryptoExchange.Net.Clients;
using CryptoExchange.Net.Converters.MessageParsing;
using CryptoExchange.Net.Converters.MessageParsing.DynamicConverters;
using CryptoExchange.Net.Converters.SystemTextJson;
using CryptoExchange.Net.Interfaces;
using CryptoExchange.Net.Objects;
using CryptoExchange.Net.Objects.Errors;
using CryptoExchange.Net.Objects.Sockets;
using CryptoExchange.Net.SharedApis;
using CryptoExchange.Net.Sockets;
using CryptoExchange.Net.Sockets.Default;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;

namespace CoinW.Net.Clients.FuturesApi
{
    /// <summary>
    /// Client providing access to the CoinW Futures websocket Api
    /// </summary>
    internal partial class CoinWSocketClientFuturesApi : SocketApiClient<CoinWEnvironment, CoinWFuturesAuthenticationProvider, CoinWCredentials>, ICoinWSocketClientFuturesApi
    {
        private readonly Lazy<CoinWSocketClientFuturesSharedApi> _sharedApi;

        #region constructor/destructor

        /// <summary>
        /// ctor
        /// </summary>
        internal CoinWSocketClientFuturesApi(ILoggerFactory? loggerFactory, CoinWSocketOptions options) :
            base(loggerFactory, CoinWExchange.Metadata.Id, options.Environment.SocketClientAddress!, options, options.FuturesOptions)
        {
            _sharedApi = new(() => new CoinWSocketClientFuturesSharedApi(this));

            RegisterPeriodicQuery(
                "ping",
                TimeSpan.FromSeconds(5),
                x => new CoinWPingQuery(),
                (connection, result) =>
                {
                    if (result.Error?.ErrorType == ErrorType.Timeout)
                    {
                        // Ping timeout, reconnect
                        _logger.LogWarning("[Sckt {SocketId}] Ping response timeout, reconnecting", connection.SocketId);
                        _ = connection.TriggerReconnectAsync();
                    }
                });
        }
        #endregion

        /// <inheritdoc />
        protected override IMessageSerializer CreateSerializer() => new SystemTextJsonMessageSerializer(CoinWExchange._serializerContext);
        /// <inheritdoc />
        public override ISocketMessageHandler CreateMessageConverter(WebSocketMessageType messageType) => new CoinWSocketFuturesMessageHandler();

        /// <inheritdoc />
        protected override CoinWFuturesAuthenticationProvider CreateAuthenticationProvider(CoinWCredentials credentials)
            => new CoinWFuturesAuthenticationProvider(credentials);

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToTickerUpdatesAsync(string symbol, Action<DataEvent<CoinWFuturesTickerUpdate>> onMessage, CancellationToken ct = default)
        {
            var internalHandler = new Action<DateTime, string?, CoinWSocketResponse<CoinWFuturesTickerUpdate>>((receiveTime, originalData, data) =>
            {
                onMessage(
                    new DataEvent<CoinWFuturesTickerUpdate>(CoinWExchange.ExchangeName, data.Data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithStreamId(data.Type)
                        .WithSymbol(data.Data.Symbol)
                    );
            });

            var subscription = new CoinWFuturesSubscription<CoinWFuturesTickerUpdate>(_logger, "ticker_swap", symbol, symbol, null, internalHandler, false);
            return await SubscribeAsync(BaseAddress.AppendPath("perpum"), subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToOrderBookUpdatesAsync(string symbol, Action<DataEvent<CoinWFuturesOrderBook>> onMessage, CancellationToken ct = default)
        {
            var internalHandler = new Action<DateTime, string?, CoinWSocketResponse<CoinWFuturesOrderBook>>((receiveTime, originalData, data) =>
            {
                UpdateTimeOffset(data.Data.Timestamp);

                onMessage(
                    new DataEvent<CoinWFuturesOrderBook>(CoinWExchange.ExchangeName, data.Data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithStreamId(data.Type)
                        .WithSymbol(data.Data.Symbol)
                        .WithDataTimestamp(data.Data.Timestamp, GetTimeOffset())
                        .WithSequenceNumber(data.Time)
                    );
            });

            var subscription = new CoinWFuturesSubscription<CoinWFuturesOrderBook>(_logger, "depth", symbol, symbol, null, internalHandler, false);
            return await SubscribeAsync(BaseAddress.AppendPath("perpum"), subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToTradeUpdatesAsync(string symbol, Action<DataEvent<CoinWFuturesTrade[]>> onMessage, CancellationToken ct = default)
        {
            var internalHandler = new Action<DateTime, string?, CoinWSocketResponse<CoinWFuturesTrade[]>>((receiveTime, originalData, data) =>
            {
                var timestamp = data.Data.Max(x => x.Timestamp);
                UpdateTimeOffset(timestamp);

                onMessage(
                    new DataEvent<CoinWFuturesTrade[]>(CoinWExchange.ExchangeName, data.Data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithStreamId(data.Type)
                        .WithSymbol(data.PairCode)
                        .WithDataTimestamp(timestamp, GetTimeOffset())
                    );
            });

            var subscription = new CoinWFuturesSubscription<CoinWFuturesTrade[]>(_logger, "fills", symbol, symbol, null, internalHandler, false);
            return await SubscribeAsync(BaseAddress.AppendPath("perpum"), subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToKlineUpdatesAsync(string symbol, FuturesKlineIntervalStream interval, Action<DataEvent<CoinWFuturesStreamKline>> onMessage, CancellationToken ct = default)
        {
            var internalHandler = new Action<DateTime, string?, CoinWSocketResponse<CoinWFuturesStreamKline>>((receiveTime, originalData, data) =>
            {
                onMessage(
                    new DataEvent<CoinWFuturesStreamKline>(CoinWExchange.ExchangeName, data.Data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithStreamId(data.Type)
                        .WithSymbol(data.PairCode)
                    );
            });

            var subscription = new CoinWFuturesSubscription<CoinWFuturesStreamKline>(_logger, "candles_swap_utc", symbol, symbol, interval, internalHandler, false);
            return await SubscribeAsync(BaseAddress.AppendPath("perpum"), subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToIndexPriceUpdatesAsync(string symbol, Action<DataEvent<CoinWPrice>> onMessage, CancellationToken ct = default)
        {
            var internalHandler = new Action<DateTime, string?, CoinWSocketResponse<CoinWPrice>>((receiveTime, originalData, data) =>
            {
                onMessage(
                    new DataEvent<CoinWPrice>(CoinWExchange.ExchangeName, data.Data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithStreamId(data.Type)
                        .WithSymbol(data.Data.Symbol)
                    );
            });

            var subscription = new CoinWFuturesSubscription<CoinWPrice>(_logger, "index_price", symbol, symbol, null, internalHandler, false);
            return await SubscribeAsync(BaseAddress.AppendPath("perpum"), subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToMarkPriceUpdatesAsync(string symbol, Action<DataEvent<CoinWPrice>> onMessage, CancellationToken ct = default)
        {
            var internalHandler = new Action<DateTime, string?, CoinWSocketResponse<CoinWPrice>>((receiveTime, originalData, data) =>
            {
                onMessage(
                    new DataEvent<CoinWPrice>(CoinWExchange.ExchangeName, data.Data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithStreamId(data.Type)
                        .WithSymbol(data.Data.Symbol)
                    );
            });

            var subscription = new CoinWFuturesSubscription<CoinWPrice>(_logger, "mark_price", symbol, symbol, null, internalHandler, false);
            return await SubscribeAsync(BaseAddress.AppendPath("perpum"), subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToFundingRateUpdatesAsync(string symbol, Action<DataEvent<CoinWFundingRate>> onMessage, CancellationToken ct = default)
        {
            var internalHandler = new Action<DateTime, string?, CoinWSocketResponse<CoinWFundingRate>>((receiveTime, originalData, data) =>
            {
                onMessage(
                    new DataEvent<CoinWFundingRate>(CoinWExchange.ExchangeName, data.Data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithStreamId(data.Type)
                        .WithSymbol(data.Data.Symbol)
                    );
            });

            var subscription = new CoinWFuturesSubscription<CoinWFundingRate>(_logger, "funding_rate", symbol, symbol, null, internalHandler, false);
            return await SubscribeAsync(BaseAddress.AppendPath("perpum"), subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToOrderUpdatesAsync(Action<DataEvent<CoinWFuturesOrder[]>> onMessage, CancellationToken ct = default)
        {
            var internalHandler = new Action<DateTime, string?, CoinWSocketResponse<CoinWFuturesOrder[]>>((receiveTime, originalData, data) =>
            {
                DateTime? timestamp = null;
                if (data.Data.Length != 0)
                {
                    timestamp = data.Data.Max(x => x.UpdateTime);
                    UpdateTimeOffset(timestamp.Value);
                }

                onMessage(
                    new DataEvent<CoinWFuturesOrder[]>(CoinWExchange.ExchangeName, data.Data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithStreamId(data.Type)
                        .WithSymbol(data.Data.FirstOrDefault()?.Symbol)
                        .WithDataTimestamp(timestamp, GetTimeOffset())
                    );
            });

            var subscription = new CoinWFuturesSubscription<CoinWFuturesOrder[]>(_logger, "order", null, null, null, internalHandler, true);
            return await SubscribeAsync(BaseAddress.AppendPath("perpum"), subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToPositionUpdatesAsync(Action<DataEvent<CoinWPosition[]>> onMessage, CancellationToken ct = default)
        {
            var internalHandler = new Action<DateTime, string?, CoinWSocketResponse<CoinWPosition[]>>((receiveTime, originalData, data) =>
            {
                DateTime? timestamp = null;
                if (data.Data.Length != 0)
                {
                    timestamp = data.Data.Max(x => x.UpdateTime);
                    UpdateTimeOffset(timestamp.Value);
                }

                onMessage(
                    new DataEvent<CoinWPosition[]>(CoinWExchange.ExchangeName, data.Data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithStreamId(data.Type)
                        .WithSymbol(data.Data.FirstOrDefault()?.Symbol)
                        .WithDataTimestamp(timestamp, GetTimeOffset())
                    );
            });

            var subscription = new CoinWFuturesSubscription<CoinWPosition[]>(_logger, "position", null, null, null, internalHandler, true);
            return await SubscribeAsync(BaseAddress.AppendPath("perpum"), subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToPositionDetailUpdatesAsync(Action<DataEvent<CoinWPositionChange[]>> onMessage, CancellationToken ct = default)
        {
            var internalHandler = new Action<DateTime, string?, CoinWSocketResponse<CoinWPositionChange[]>>((receiveTime, originalData, data) =>
            {
                DateTime? timestamp = null;
                if (data.Data.Length != 0)
                {
                    timestamp = data.Data.Max(x => x.UpdateTime);
                    UpdateTimeOffset(timestamp.Value);
                }

                onMessage(
                    new DataEvent<CoinWPositionChange[]>(CoinWExchange.ExchangeName, data.Data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithStreamId(data.Type)
                        .WithSymbol(data.Data.FirstOrDefault()?.Symbol)
                        .WithDataTimestamp(timestamp, GetTimeOffset())
                    );
            });

            var subscription = new CoinWFuturesSubscription<CoinWPositionChange[]>(_logger, "position_change", null, null, null, internalHandler, true);
            return await SubscribeAsync(BaseAddress.AppendPath("perpum"), subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToBalanceUpdatesAsync(Action<DataEvent<CoinWFuturesBalanceUpdate[]>> onMessage, CancellationToken ct = default)
        {
            var internalHandler = new Action<DateTime, string?, CoinWSocketResponse<CoinWFuturesBalanceUpdate[]>>((receiveTime, originalData, data) =>
            {
                onMessage(
                    new DataEvent<CoinWFuturesBalanceUpdate[]>(CoinWExchange.ExchangeName, data.Data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithStreamId(data.Type)
                    );
            });

            var subscription = new CoinWFuturesSubscription<CoinWFuturesBalanceUpdate[]>(_logger, "assets", null, null, null, internalHandler, true);
            return await SubscribeAsync(BaseAddress.AppendPath("perpum"), subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToMarginConfigUpdatesAsync(Action<DataEvent<CoinWMarginInfo[]>> onMessage, CancellationToken ct = default)
        {
            var internalHandler = new Action<DateTime, string?, CoinWSocketResponse<CoinWMarginInfo[]>>((receiveTime, originalData, data) =>
            {
                onMessage(
                    new DataEvent<CoinWMarginInfo[]>(CoinWExchange.ExchangeName, data.Data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithStreamId(data.Type)
                    );
            });

            var subscription = new CoinWFuturesSubscription<CoinWMarginInfo[]>(_logger, "user_setting", null, null, null, internalHandler, true);
            return await SubscribeAsync(BaseAddress.AppendPath("perpum"), subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public ICoinWSocketClientFuturesApiShared SharedClient => _sharedApi.Value;
        /// <inheritdoc />
        public ICoinWSocketClientFuturesSharedApi SharedApi => _sharedApi.Value;

        /// <inheritdoc />
        public override string FormatSymbol(string baseAsset, string quoteAsset, TradingMode tradingMode, DateTime? deliverDate = null)
            => CoinWExchange.FormatSymbol(baseAsset, quoteAsset, tradingMode, deliverDate);
    }
}
