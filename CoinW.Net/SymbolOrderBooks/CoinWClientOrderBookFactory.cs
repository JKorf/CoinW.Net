using CoinW.Net.Interfaces.Clients;
using CryptoExchange.Net.OrderBook.V2;
using CryptoExchange.Net.OrderBook.V2.Interfaces;
using CryptoExchange.Net.SharedApis;
using Microsoft.Extensions.Logging;
using System;

namespace CoinW.Net.SymbolOrderBooks
{
    /// <summary>
    /// Client order book factory
    /// </summary>
    public class CoinWClientOrderBookFactory : ClientOrderBookFactory, IClientOrderBookFactory
    {
        /// <summary>
        /// ctor
        /// </summary>
        public CoinWClientOrderBookFactory(ILoggerFactory logger, ICoinWSharedApiClient api) : base(logger, api)
        {
        }

        /// <inheritdoc />
        protected override bool ForceSnapshotSubscription(TradingMode mode) => true;

        /// <inheritdoc />
        public override IClientOrderBook Create(SharedSymbol symbol, int? levels = null, ExchangeParameters? exchangeParameters = null)
        {
            var config = new BookConfig(levels, levels)
            {
            };
            return Create(symbol, config, exchangeParameters);
        }
    }
}
