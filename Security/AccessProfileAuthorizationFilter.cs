using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ITServiceDeskApp.Security;

public sealed class AccessProfileAuthorizationFilter : IAuthorizationFilter
{
    private static readonly HashSet<string> InventoryAndMaintenanceControllers = new(StringComparer.OrdinalIgnoreCase)
    {
        "Inventory", "InventoryHub", "InventoryMaster", "MaintenanceAppointments",
        "MaintenanceInventory", "MaintenanceRepairs", "MaintenanceReports", "MaintenanceTechnicians", "Tickets"
    };

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var user = context.HttpContext.User;
        if (user.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var profile = UserAccessProfiles.Resolve(user);
        var email = user.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value;
        // Use the current configured permissions even when a session has an older profile claim.
        var isConfiguredAdministrator = UserAccessProfiles.IsAdministrator(email);
        var controller = context.RouteData.Values["controller"]?.ToString() ?? string.Empty;
        if (controller.Equals("Account", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var action = context.ActionDescriptor.RouteValues["action"] ?? string.Empty;
        if (controller.Equals("SiteActivity", StringComparison.OrdinalIgnoreCase))
        {
            if (!action.Equals("Pulse", StringComparison.OrdinalIgnoreCase) && !SiteActivityPolicy.CanView(user)) context.Result=new ForbidResult();
            return;
        }
        if (controller.Equals("MaintenanceTechnicians", StringComparison.OrdinalIgnoreCase) &&
            !isConfiguredAdministrator && !action.Equals("Index", StringComparison.OrdinalIgnoreCase))
        {
            context.Result = new ForbidResult();
            return;
        }
        var isDeletion = HttpMethods.IsDelete(context.HttpContext.Request.Method) ||
            action.Contains("delete", StringComparison.OrdinalIgnoreCase) ||
            action.Contains("remove", StringComparison.OrdinalIgnoreCase);
        if (isDeletion && !isConfiguredAdministrator)
        {
            context.Result = new ForbidResult();
            return;
        }

        if (controller.Equals("Audit", StringComparison.OrdinalIgnoreCase) && !isConfiguredAdministrator)
        {
            context.Result = new ForbidResult();
            return;
        }

        if (string.IsNullOrWhiteSpace(profile) || isConfiguredAdministrator)
        {
            return;
        }

        var isReadRequest = HttpMethods.IsGet(context.HttpContext.Request.Method) ||
                            HttpMethods.IsHead(context.HttpContext.Request.Method);
        if (UserAccessProfiles.HasAdditionalMaintenanceAccess(user) &&
            UserAccessProfiles.IsAdditionalMaintenanceRoute(controller, action)) return;
        if (controller.Equals("Operaciones", StringComparison.OrdinalIgnoreCase) &&
            (action.Equals("Inspeccion360", StringComparison.OrdinalIgnoreCase) ||
             (isReadRequest && new[] { "DescargarInspeccion360", "DashboardInspeccion360" }.Contains(action, StringComparer.OrdinalIgnoreCase))) &&
            ITServiceDeskApp.Services.Inspection360Catalog.CanSave(user)) return;
        if(controller.Equals("MaintenanceBreakdowns",StringComparison.OrdinalIgnoreCase) && ITServiceDeskApp.Services.OperationalBreakdownClosure.CanClose(user)) return;
        if(controller.Equals("Operaciones",StringComparison.OrdinalIgnoreCase) && action.Equals("ActualizarMetaProduccionMensual",StringComparison.OrdinalIgnoreCase) && UserAccessProfiles.CanEditProductionGoals(user)) return;
        if(controller.Equals("Operaciones",StringComparison.OrdinalIgnoreCase) && action.Equals("MaestroEstado",StringComparison.OrdinalIgnoreCase) && UserAccessProfiles.CanChangeMasterState(user)) return;
        var isToneladasUpload = HttpMethods.IsPost(context.HttpContext.Request.Method) &&
            controller.Equals("Operaciones", StringComparison.OrdinalIgnoreCase) &&
            action.Equals("SeguimientoToneladas", StringComparison.OrdinalIgnoreCase);

        // H&S completes documentary forms in Operations without receiving unrelated Operations write access.
        if (controller.Equals("Operaciones", StringComparison.OrdinalIgnoreCase) && UserAccessProfiles.CanCompleteHsDocuments(user) &&
            new[] { "ControlDocumentos", "ActualizarControlDocumentos", "ActualizarControlDocumentosMasivo", "CrearControlDocumentosRegistro",
                "NuevoIngresoPersonal", "NuevoIngresoEquipoGondola", "ResolveTareaPadreIngresoPersonal", "ResolveTareaPadreIngresoEquipoGondola",
                "GetIngresoPersonalRequests", "GetIngresoPersonalRequestById", "GetIngresoPersonalTraceHistory", "GetIngresoEquipoGondolaRequests", "GetIngresoEquipoGondolaRequestById", "GetIngresoEquipoGondolaTraceHistory" }.Contains(action, StringComparer.OrdinalIgnoreCase))
            return;

        // These shared master actions also validate the requested catalog in the controller.
        if (controller.Equals("Operaciones", StringComparison.OrdinalIgnoreCase) && action.Equals("ActualizarEstadoEquipo", StringComparison.OrdinalIgnoreCase) &&
            ITServiceDeskApp.Services.OperationalFleetBoard.CanChangeStatus(user)) return;
        if (controller.Equals("Operaciones", StringComparison.OrdinalIgnoreCase) && new[] { "ActualizarEstadoEquipo", "AsignarConductorEquipo", "Averias", "AveriaDetalle", "NuevaAveria", "ImportarInspeccionesImc" }.Contains(action, StringComparer.OrdinalIgnoreCase) &&
            ITServiceDeskApp.Services.OperationalFleetBoard.CanManage(user)) return;

        if (controller.Equals("Operaciones", StringComparison.OrdinalIgnoreCase) &&
            UserAccessProfiles.CanMaintainDrivers(user) &&
            new[] { "Maestros", "MaestroPlantilla", "MaestroNuevo", "MaestroImportar", "ConductorEditar", "ConductorEstado" }.Contains(action, StringComparer.OrdinalIgnoreCase))
            return;

        var permitted = profile switch
        {
            UserAccessProfiles.PurchasingEditor => InventoryAndMaintenanceControllers.Contains(controller),
            UserAccessProfiles.MaintenanceEditor =>
                controller.StartsWith("Maintenance", StringComparison.OrdinalIgnoreCase) || controller.Equals("Tickets", StringComparison.OrdinalIgnoreCase),
            UserAccessProfiles.SupervisorOperations =>
                (controller.Equals("Operaciones", StringComparison.OrdinalIgnoreCase) &&
                 (isReadRequest || (HttpMethods.IsPost(context.HttpContext.Request.Method) && action.Equals("SaveDriverScoreCase", StringComparison.OrdinalIgnoreCase)))),
            UserAccessProfiles.InventoryMaintenance =>
                InventoryAndMaintenanceControllers.Contains(controller) ||
                (controller.Equals("Operaciones", StringComparison.OrdinalIgnoreCase) &&
                 action.Equals("Dashboard", StringComparison.OrdinalIgnoreCase)),
            UserAccessProfiles.OperationsEditor => controller.Equals("Operaciones", StringComparison.OrdinalIgnoreCase),
            UserAccessProfiles.OperationsHsEditor =>
                controller.Equals("Hs", StringComparison.OrdinalIgnoreCase) ||
                controller.Equals("HsDriverScore", StringComparison.OrdinalIgnoreCase) ||
                (controller.Equals("Operaciones", StringComparison.OrdinalIgnoreCase) &&
                 (isReadRequest || isToneladasUpload ||
                  (HttpMethods.IsPost(context.HttpContext.Request.Method) &&
                   (action.Equals("NuevaInfraccion", StringComparison.OrdinalIgnoreCase) ||
                    action.Equals("SaveDriverScoreCase", StringComparison.OrdinalIgnoreCase))))),
            UserAccessProfiles.OperationsHsReadOnly or UserAccessProfiles.OperationsHsReporter =>
                isToneladasUpload || (profile == UserAccessProfiles.OperationsHsReporter && HttpMethods.IsPost(context.HttpContext.Request.Method) && action.Equals("SaveDriverScoreCase", StringComparison.OrdinalIgnoreCase) &&
                    (controller.Equals("Operaciones", StringComparison.OrdinalIgnoreCase) || controller.Equals("HsDriverScore", StringComparison.OrdinalIgnoreCase))) ||
                (isReadRequest && (controller.Equals("Operaciones", StringComparison.OrdinalIgnoreCase) ||
                                  controller.Equals("Hs", StringComparison.OrdinalIgnoreCase) || controller.Equals("HsDriverScore", StringComparison.OrdinalIgnoreCase))),
            _ => false
        };

        if (!permitted)
        {
            context.Result = new ForbidResult();
        }
    }
}
