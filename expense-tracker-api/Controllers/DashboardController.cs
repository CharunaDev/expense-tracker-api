using System.Security.Claims;
using expense_tracker_api.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace expense_tracker_api.Controllers;

    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class DashboardController : ControllerBase
    {
        private readonly IDashboardService _dashboardService;
        private readonly ILogger<DashboardController> _logger;

        public DashboardController(
            IDashboardService dashboardService,
            ILogger<DashboardController> logger)
        {
            _dashboardService = dashboardService;
            _logger = logger;
        }

        private int GetUserId()
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return userIdClaim != null ? int.Parse(userIdClaim) : 0;
        }

        [HttpGet]
        public async Task<IActionResult> GetDashboardData()
        {
            try
            {
                var userId = GetUserId();
                _logger.LogInformation("Getting dashboard data for user {UserId}", userId);
                
                var dashboardData = await _dashboardService.GetDashboardDataAsync(userId);
                return Ok(dashboardData);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting dashboard data");
                return StatusCode(500, new { error = "An error occurred while fetching dashboard data" });
            }
        }

        [HttpGet("summary")]
        public async Task<IActionResult> GetDashboardSummary()
        {
            try
            {
                var userId = GetUserId();
                _logger.LogInformation("Getting dashboard summary for user {UserId}", userId);
                
                var dashboardData = await _dashboardService.GetDashboardDataAsync(userId);
                
                var summary = new
                {
                    dashboardData.TotalExpenses,
                    dashboardData.TotalIncomes,
                    dashboardData.CurrentBalance,
                    dashboardData.CurrentMonthExpenses
                };
                
                return Ok(summary);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting dashboard summary");
                return StatusCode(500, new { error = "An error occurred while fetching dashboard summary" });
            }
        }

        [HttpGet("recent-transactions")]
        public async Task<IActionResult> GetRecentTransactions([FromQuery] int count = 5)
        {
            try
            {
                var userId = GetUserId();
                _logger.LogInformation("Getting recent transactions for user {UserId}", userId);
                
                var dashboardData = await _dashboardService.GetDashboardDataAsync(userId);
                var recentTransactions = dashboardData.RecentTransactions.Take(count);
                
                return Ok(recentTransactions);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting recent transactions");
                return StatusCode(500, new { error = "An error occurred while fetching recent transactions" });
            }
        }

        [HttpGet("expense-by-category")]
        public async Task<IActionResult> GetExpenseByCategory()
        {
            try
            {
                var userId = GetUserId();
                _logger.LogInformation("Getting expense by category for user {UserId}", userId);
                
                var dashboardData = await _dashboardService.GetDashboardDataAsync(userId);
                return Ok(dashboardData.ExpenseByCategory);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting expense by category");
                return StatusCode(500, new { error = "An error occurred while fetching expense by category" });
            }
        }

        [HttpGet("monthly-trend")]
        public async Task<IActionResult> GetMonthlyTrend([FromQuery] int months = 6)
        {
            try
            {
                var userId = GetUserId();
                _logger.LogInformation("Getting monthly trend for user {UserId}", userId);
                
                var dashboardData = await _dashboardService.GetDashboardDataAsync(userId);
                var monthlyTrend = dashboardData.ExpenseByMonth.TakeLast(months);
                
                return Ok(monthlyTrend);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting monthly trend");
                return StatusCode(500, new { error = "An error occurred while fetching monthly trend" });
            }
        }
    }