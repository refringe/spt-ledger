using Ledger.Services;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Utils;

namespace Ledger.Routers;

[Injectable(TypePriority = OnLoadOrder.Routers)]
public class ClientRouter(JsonUtil jsonUtil, ClientApi clientApi)
    : StaticRouter(
        jsonUtil,
        [
            new RouteAction<EmptyRequestData>(
                "/ledger/client-config",
                (url, info, sessionId, output, cancellationToken) => ValueTask.FromResult(clientApi.SettingsJson())
            ),
            new RouteAction<EmptyRequestData>(
                "/ledger/state",
                (url, info, sessionId, output, cancellationToken) =>
                    ValueTask.FromResult(clientApi.StateJson(sessionId))
            ),
        ]
    ) { }
