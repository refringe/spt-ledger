# Ledger

This is a mod for [Single Player Tarkov](https://www.sp-tarkov.com/).

Ledger is a trader who keeps no stock of his own. Sell him anything and he passes each item on to whoever pays the most for it: another trader, or a buyer on the flea market.

Ledger is loosely based on the mod [The Broker](https://github.com/nightingale262/spt-aki-broker-trader), created by Nightingale.

## Features:

- Sell everything in one place. Each item goes to the trader that pays the most for it.
- Sales count toward the trader the item ends up with, exactly as if you had sold it to them yourself, so your loyalty progress is unaffected.
- When the flea market pays more than every trader (after its fee), the item sells there at once. No listing is made and none of your offer slots are used.
- Flea market sales are priced in the middle of the market (the 40th to 60th percentile of the offers listed for the item), not at the best offer.
- Ledger keeps a 2.5% fee from each sale. The trader he sells to still counts the full amount toward your loyalty.
- Items banned from the flea market always go to a trader. Fence is the buyer of last resort.
- Containers that still hold items cannot be sold. Empty a backpack, rig or case first. Weapons with attachments, loaded magazines and ammo boxes sell as one item.
- Currency exchange: Ledger stocks the cheapest dollar and euro offers of the other traders, and buys dollars and euros for roubles.
- Traders added by other mods are considered too.
- Every price and decision is worked out on the server.
- The client plugin shows what you will really be paid on the trade screen, and tells you where each item went after a sale.
- Web-based configuration UI.

_\*Many of these options are configurable._

## How Offers Are Compared:

- A trader's offer is the item's value less that trader's cut, at your current loyalty level with them.
- Some traders pay in dollars or euros. By default that money is valued at the game's own exchange rate. You can choose to value it at what the currency costs to buy from a trader, which favours those traders.
- The flea market offer starts from the offers currently listed for the item. They are sorted by price and the ones between the two configured percentiles are averaged. The flea market fee is then taken off.
- Items with no comparable offers (assembled weapons, for example) use the server's flea market price for each part.
- Ledger's fee is taken off every offer before they are compared. Currency exchange carries no fee.
- Traders you have loyalty levels left to gain with are favoured. Each level still to gain makes that trader's offer count for 15% more when Ledger picks a buyer, so a trader at level 1 is preferred over a similar offer from a trader at level 2. You are still paid the trader's real price.
- A share of each trader's items is reserved for that trader and never offered on the flea market: 30% for each loyalty level you still have to gain with them. With a four level trader that is 90% of their items at level 1, 60% at level 2, 30% at level 3 and none at max, so flea sales grow step by step as your traders level up. Which items are reserved is fixed per item, so the price Ledger shows is the price he pays.
- Ledger charges more for a flea market sale when a trader would have bought the item: 30% on top of his fee, and a further 5% for each loyalty level you still have to gain with that trader. Items only Fence would buy carry no surcharge.
- After that, the flea market still has to beat the best trader offer by 25% before an item is sold there.
- By default Ledger only deals with traders you have unlocked, and only uses the flea market once your character can.

## Requirements:

The mod has two parts, a server mod and a client plugin, and both ship in the same download. The server mod works on its own. Without the client plugin the trade screen shows an estimate, and the amount you are paid can differ from it.

## Fika:

Ledger works with [Fika](https://github.com/project-fika).

- **Server mod:** install it on the SPT server that hosts the Fika raids. Every sale is worked out on the server for the player who made it, so players can be at different loyalty levels and still be paid correctly.
- **Players:** each player who wants the real payout shown on the trade screen needs the client plugin. Without it that player sees an estimate.
- **Headless client:** does not need the client plugin.
- **Fika mod lists:** if your Fika server config lists required or optional client mods, add `com.refringe.ledger` to the optional list, or Fika will reject players who have the plugin.

## To Install:

1. Decompress the contents of the download into your root SPT directory.
2. Configure the mod using the web UI at `https://<server-address>/ledger` (requires the SPT server to be running), or edit `SPT_Runtime/user/mods/Refringe-Ledger/config.json` directly.

If you experience any problems, please [submit a detailed bug report](https://github.com/refringe/spt-ledger/issues).

## To Build Locally:

This project is built with the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

To build the project locally:

1. Clone the repository.
2. Run `.\build.ps1` in the project root.
3. The distributable zip will be created at `Ledger-<version>.zip` in the project root.
