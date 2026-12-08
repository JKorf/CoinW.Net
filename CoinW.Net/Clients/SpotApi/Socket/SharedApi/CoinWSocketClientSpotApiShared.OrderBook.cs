using CoinW.Net.Clients.FuturesApi;
using CoinW.Net.Interfaces.Clients.SpotApi;
using CoinW.Net.Objects.Models;
using CryptoExchange.Net;
using CryptoExchange.Net.Objects;
using CryptoExchange.Net.Objects.Sockets;
using CryptoExchange.Net.SharedApis;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace CoinW.Net.Clients.SpotApi
{
    internal partial class CoinWSocketClientSpotSharedApi
    {
        public SubscribeOrderBookOptions SubscribeOrderBookOptions { get; } = new SubscribeOrderBookOptions(_exchangeName, false, new[] { 5 }, false);

        #region Subscribe To Order Book Updates

        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToOrderBookUpdatesAsync(SubscribeOrderBookRequest request, Action<DataEvent<SharedOrderBook>> handler, CancellationToken ct)
        {
            var validationError = SubscribeOrderBookOptions.ValidateRequest(request, this);
            if (validationError != null)
                return WebSocketResult.Fail<UpdateSubscription>(_exchangeName, validationError);

            var symbol = request.Symbol!.GetSymbol(FormatSymbol);
            var result = await _api.SubscribeToPartialOrderBookUpdatesAsync(symbol, update =>
            {
                handler(
                    update.ToType(
                        new SharedOrderBook(SharedQuantityType.BaseAsset, null, update.Data.Asks, update.Data.Bids)));
            }, ct).ConfigureAwait(false);

            return result;
        }

        #endregion

        #region Subscribe To Incremental Order Book Updates

        public SubscribeIncrementalOrderBookOptions SubscribeIncrementalOrderBookOptions { get; } = new SubscribeIncrementalOrderBookOptions(_exchangeName, false, [], true, SharedOrderBookSubscriptionType.OnlyIncremental)
        {
        };
        public async Task<WebSocketResult<UpdateSubscription>> SubscribeToIncrementalOrderBookUpdatesAsync(SubscribeOrderBookRequest request, Action<DataEvent<SharedIncrementalOrderBook>> handler, CancellationToken ct)
        {
            var validationError = SubscribeIncrementalOrderBookOptions.ValidateRequest(request, this);
            if (validationError != null)
                return WebSocketResult.Fail<UpdateSubscription>(_exchangeName, validationError);

            var symbol = request.SymbolName(FormatSymbol);
            var result = await _api.SubscribeToOrderBookUpdatesAsync(
                symbol,
                update =>
                {
                    handler(update.ToType(new SharedIncrementalOrderBook(
                        SharedQuantityType.BaseAsset,
                        update.Data.StartSequence,
                        update.Data.EndSequence,
                        update.Data.Asks,
                        update.Data.Bids
                        )));
                }
            , ct).ConfigureAwait(false);

            return result;

        }

        #endregion
    }
}
