using CoinW.Net.Clients.MessageHandlers;
using CoinW.Net.Enums;
using CoinW.Net.Interfaces.Clients;
using CoinW.Net.Interfaces.Clients.SpotApi;
using CoinW.Net.Objects.Internal;
using CoinW.Net.Objects.Models;
using CoinW.Net.Objects.Options;
using CoinW.Net.Objects.Sockets;
using CoinW.Net.Objects.Sockets.Subscriptions;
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

namespace CoinW.Net.Clients.SpotApi
{
    /// <summary>
    /// Client providing access to the CoinW Spot websocket Api
    /// </summary>
    internal partial class CoinWSocketClientSpotApi : SocketApiClient<CoinWEnvironment, CoinWSpotAuthenticationProvider, CoinWCredentials>, ICoinWSocketClientSpotApi
    {
        #region fields
        private readonly CoinWSocketClientSpotSharedApi _sharedApi;

        private ICoinWRestClient _restClient;
        #endregion

        #region constructor/destructor

        /// <summary>
        /// ctor
        /// </summary>
        internal CoinWSocketClientSpotApi(ILoggerFactory? loggerFactory, CoinWSocketOptions options) :
            base(loggerFactory, CoinWExchange.Metadata.Id, options.Environment.SocketClientAddress!, options, options.SpotOptions)
        {
            _restClient = new CoinWRestClient(opts =>
            {
                opts.Environment = options.Environment;
                opts.Proxy = options.Proxy;
            });

            _sharedApi = new CoinWSocketClientSpotSharedApi(this);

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
        public override ISocketMessageHandler CreateMessageConverter(WebSocketMessageType messageType) => new CoinWSocketSpotMessageHandler();

        /// <inheritdoc />
        protected override CoinWSpotAuthenticationProvider CreateAuthenticationProvider(CoinWCredentials credentials)
            => new CoinWSpotAuthenticationProvider(credentials);

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToTickerUpdatesAsync(string symbol, Action<DataEvent<CoinWTickerUpdate>> onMessage, CancellationToken ct = default)
        {
            var result = await CoinWUtils.GetSymbolIdFromNameAsync(_restClient, symbol).ConfigureAwait(false);
            if (!result.Success)
                return WebSocketResult.Fail<UpdateSubscription>(Exchange, result.Error);

            var internalHandler = new Action<DateTime, string?, CoinWTickerUpdate, long>((receiveTime, originalData, data, seq) =>
            {
                onMessage(
                    new DataEvent<CoinWTickerUpdate>(CoinWExchange.ExchangeName, data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithSymbol(symbol)
                        .WithStreamId("ticker")
                    );
            });

            var subscription = new CoinWWrappedSubscription<CoinWTickerUpdate>(_logger, "ticker", result.Data.ToString(), null, internalHandler, false);
            return await SubscribeAsync(subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToAllTickerUpdatesAsync(Action<DataEvent<CoinWSymbolUpdate[]>> onMessage, CancellationToken ct = default)
        {
            var internalHandler = new Action<DateTime, string?, CoinWSymbolUpdate[], long>((receiveTime, originalData, data, seq) =>
            {
                onMessage(
                    new DataEvent<CoinWSymbolUpdate[]>(CoinWExchange.ExchangeName, data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithStreamId("ticker_all")
                    );
            });

            var subscription = new CoinWWrappedSubscription<CoinWSymbolUpdate[]>(_logger, "ticker_all", null, null, internalHandler, false);
            return await SubscribeAsync(subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToOrderBookUpdatesAsync(string symbol, Action<DataEvent<CoinWOrderBookUpdate>> onMessage, CancellationToken ct = default)
        {
            var result = await CoinWUtils.GetSymbolIdFromNameAsync(_restClient, symbol).ConfigureAwait(false);
            if (!result.Success)
                return WebSocketResult.Fail<UpdateSubscription>(Exchange, result.Error);

            var internalHandler = new Action<DateTime, string?, CoinWOrderBookUpdate, long>((receiveTime, originalData, data, seq) =>
            {
                onMessage(
                    new DataEvent<CoinWOrderBookUpdate>(CoinWExchange.ExchangeName, data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithSymbol(symbol)
                        .WithStreamId("depth")
                        .WithSequenceNumber(seq)
                    );
            });

            var subscription = new CoinWWrappedSubscription<CoinWOrderBookUpdate>(_logger, "depth", result.Data.ToString(), null, internalHandler, false);
            return await SubscribeAsync(subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToPartialOrderBookUpdatesAsync(string symbol, Action<DataEvent<CoinWOrderBookSnapshotUpdate>> onMessage, CancellationToken ct = default)
        {
            var result = await CoinWUtils.GetSymbolIdFromNameAsync(_restClient, symbol).ConfigureAwait(false);
            if (!result.Success)
                return WebSocketResult.Fail<UpdateSubscription>(Exchange, result.Error);

            var internalHandler = new Action<DateTime, string?, CoinWOrderBookSnapshotUpdate, long>((receiveTime, originalData, data, seq) =>
            {
                UpdateTimeOffset(data.Timestamp);

                onMessage(
                    new DataEvent<CoinWOrderBookSnapshotUpdate>(CoinWExchange.ExchangeName, data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithSymbol(symbol)
                        .WithStreamId("depth_snapshot")
                        .WithDataTimestamp(data.Timestamp, GetTimeOffset())
                        .WithSequenceNumber(seq)
                    );
            });

            var subscription = new CoinWWrappedSubscription<CoinWOrderBookSnapshotUpdate>(_logger, "depth_snapshot", result.Data.ToString(), null, internalHandler, false);
            return await SubscribeAsync(subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToKlineUpdatesAsync(string symbol, KlineIntervalStream interval, Action<DataEvent<CoinWKlineUpdate>> onMessage, CancellationToken ct = default)
        {
            var result = await CoinWUtils.GetSymbolIdFromNameAsync(_restClient, symbol).ConfigureAwait(false);
            if (!result.Success)
                return WebSocketResult.Fail<UpdateSubscription>(Exchange, result.Error);

            var internalHandler = new Action<DateTime, string?, CoinWKlineUpdate, long>((receiveTime, originalData, data, seq) =>
            {
                onMessage(
                    new DataEvent<CoinWKlineUpdate>(CoinWExchange.ExchangeName, data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithSymbol(symbol)
                        .WithStreamId("candles")
                    );
            });
            var subscription = new CoinWWrappedSubscription<CoinWKlineUpdate>(_logger, "candles", result.Data.ToString(), interval, internalHandler, false);
            return await SubscribeAsync(subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToTradeUpdatesAsync(string symbol, Action<DataEvent<CoinWTradeUpdate[]>> onMessage, CancellationToken ct = default)
        {
            var result = await CoinWUtils.GetSymbolIdFromNameAsync(_restClient, symbol).ConfigureAwait(false);
            if (!result.Success)
                return WebSocketResult.Fail<UpdateSubscription>(Exchange, result.Error);

            var internalHandler = new Action<DateTime, string?, CoinWTradeUpdate[], long>((receiveTime, originalData, data, seq) =>
            {
                var timestamp = data.Max(x => x.Timestamp);
                UpdateTimeOffset(timestamp);

                onMessage(
                    new DataEvent<CoinWTradeUpdate[]>(CoinWExchange.ExchangeName, data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithSymbol(symbol)
                        .WithStreamId("fills")
                        .WithDataTimestamp(timestamp, GetTimeOffset())
                    );
            });

            var subscription = new CoinWWrappedSubscription<CoinWTradeUpdate[]>(_logger, "fills", result.Data.ToString(), null, internalHandler, false);
            return await SubscribeAsync(subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToBalanceUpdatesAsync(Action<DataEvent<CoinWBalanceUpdate>> onMessage, CancellationToken ct = default)
        {
            var internalHandler = new Action<DateTime, string?, CoinWSocketResponse<CoinWBalanceUpdate>>((receiveTime, originalData, data) =>
            {
                UpdateTimeOffset(data.Data.Timestamp);

                onMessage(
                    new DataEvent<CoinWBalanceUpdate>(CoinWExchange.ExchangeName, data.Data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithStreamId(data.Type)
                        .WithDataTimestamp(data.Data.Timestamp, GetTimeOffset())
                    );
            });

            var subscription = new CoinWSubscription<CoinWBalanceUpdate>(_logger, "assets", null, null, null, internalHandler, true);
            return await SubscribeAsync(subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToOrderUpdatesAsync(Action<DataEvent<CoinWOrderUpdate>> onMessage, CancellationToken ct = default)
        {
            var internalHandler = new Action<DateTime, string?, CoinWSocketResponse<CoinWOrderUpdate>>((receiveTime, originalData, data) =>
            {
                UpdateTimeOffset(data.Data.Timestamp);

                onMessage(
                    new DataEvent<CoinWOrderUpdate>(CoinWExchange.ExchangeName, data.Data, receiveTime, originalData)
                        .WithUpdateType(SocketUpdateType.Update)
                        .WithStreamId(data.Type)
                        .WithDataTimestamp(data.Data.Timestamp, GetTimeOffset())
                    );
            });

            var subscription = new CoinWSubscription<CoinWOrderUpdate>(_logger, "order", null, null, null, internalHandler, true);
            return await SubscribeAsync(subscription, ct).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public ICoinWSocketClientSpotApiShared SharedClient => _sharedApi;
        /// <inheritdoc />
        public ICoinWSocketClientSpotSharedApi SharedApi => _sharedApi;

        /// <inheritdoc />
        public override string FormatSymbol(string baseAsset, string quoteAsset, TradingMode tradingMode, DateTime? deliverDate = null)
            => CoinWExchange.FormatSymbol(baseAsset, quoteAsset, tradingMode, deliverDate);
    }
}
