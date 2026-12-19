using TibiaMarche_WebApp.Services.SiteMaintenance;

namespace TibiaMarche_WebApp.Models.ViewModels
{
    /// <summary>W22: the admin Maintenance page (/Admin/Maintenance).</summary>
    public class MaintenanceViewModel
    {
        public bool DatabaseConfigured { get; set; }
        public MaintenanceStatus Status { get; set; } = MaintenanceStatus.Compute(null, 0);
    }
}
