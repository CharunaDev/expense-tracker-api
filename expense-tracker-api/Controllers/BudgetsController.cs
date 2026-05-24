using System.Security.Claims;
using AutoMapper;
using expense_tracker_api.DTOs;
using expense_tracker_api.Models;
using expense_tracker_api.Repositories.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace expense_tracker_api.Controllers;

    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class BudgetsController : ControllerBase
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;
        private readonly ILogger<BudgetsController> _logger;

        public BudgetsController(
            IUnitOfWork unitOfWork,
            IMapper mapper,
            ILogger<BudgetsController> logger)
        {
            _unitOfWork = unitOfWork;
            _mapper = mapper;
            _logger = logger;
        }

        private int GetUserId()
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return userIdClaim != null ? int.Parse(userIdClaim) : 0;
        }

        [HttpGet]
        public async Task<IActionResult> GetBudgets(
            [FromQuery] int year,
            [FromQuery] int? month)
        {
            try
            {
                var userId = GetUserId();
                _logger.LogInformation("Getting budgets for user {UserId}, year {Year}, month {Month}", 
                    userId, year, month);
                
                var budgets = await _unitOfWork.Budgets.GetByUserAndMonthAsync(userId, year, month);
                
                var budgetDtos = new List<BudgetDto>();
                foreach (var budget in budgets)
                {
                    var spentAmount = await _unitOfWork.Budgets.GetSpentAmountAsync(
                        userId, budget.CategoryId, budget.Year, budget.Month);
                    
                    var budgetDto = _mapper.Map<BudgetDto>(budget);
                    budgetDto.SpentAmount = spentAmount;
                    budgetDtos.Add(budgetDto);
                }
                
                return Ok(budgetDtos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting budgets");
                return StatusCode(500, new { error = "An error occurred while fetching budgets" });
            }
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetBudgetById(int id)
        {
            try
            {
                var userId = GetUserId();
                var budget = await _unitOfWork.Budgets.GetByIdAsync(id);
                
                if (budget == null || budget.UserId != userId)
                {
                    return NotFound(new { error = "Budget not found" });
                }
                
                var spentAmount = await _unitOfWork.Budgets.GetSpentAmountAsync(
                    userId, budget.CategoryId, budget.Year, budget.Month);
                
                var budgetDto = _mapper.Map<BudgetDto>(budget);
                budgetDto.SpentAmount = spentAmount;
                
                return Ok(budgetDto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting budget {Id}", id);
                return StatusCode(500, new { error = "An error occurred while fetching budget" });
            }
        }

        [HttpPost]
        public async Task<IActionResult> CreateBudget([FromBody] CreateBudgetDto createDto)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    return BadRequest(ModelState);
                }
                
                var userId = GetUserId();
                _logger.LogInformation("Creating budget for user {UserId}", userId);
                
                // Validate month and year
                if (createDto.Month < 1 || createDto.Month > 12)
                {
                    return BadRequest(new { error = "Month must be between 1 and 12" });
                }
                
                if (createDto.Year < 2000 || createDto.Year > 2100)
                {
                    return BadRequest(new { error = "Invalid year" });
                }
                
                // Validate category belongs to user
                var category = await _unitOfWork.Categories.GetByIdAsync(createDto.CategoryId);
                if (category == null || category.UserId != userId || category.Type != "expense")
                {
                    return BadRequest(new { error = "Invalid category" });
                }
                
                // Check if budget already exists for this category and month
                var existingBudget = await _unitOfWork.Budgets.GetByCategoryAndMonthAsync(
                    userId, createDto.CategoryId, createDto.Year, createDto.Month);
                
                if (existingBudget != null)
                {
                    return BadRequest(new { error = "Budget already exists for this category and month" });
                }
                
                var budget = _mapper.Map<MonthlyBudget>(createDto);
                budget.UserId = userId;
                budget.CreatedBy = userId;
                budget.CreatedAt = DateTime.UtcNow;
                budget.IsActive = true;
                
                await _unitOfWork.Budgets.AddAsync(budget);
                await _unitOfWork.CompleteAsync();
                
                var budgetDto = _mapper.Map<BudgetDto>(budget);
                budgetDto.SpentAmount = 0;
                
                _logger.LogInformation("Budget created successfully with ID {BudgetId}", budget.Id);
                
                return Ok(budgetDto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating budget");
                return StatusCode(500, new { error = "An error occurred while creating budget" });
            }
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateBudget(int id, [FromBody] UpdateBudgetDto updateDto)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    return BadRequest(ModelState);
                }
                
                var userId = GetUserId();
                var budget = await _unitOfWork.Budgets.GetByIdAsync(id);
                
                if (budget == null || budget.UserId != userId)
                {
                    return NotFound(new { error = "Budget not found" });
                }
                
                _mapper.Map(updateDto, budget);
                budget.ModifiedAt = DateTime.UtcNow;
                budget.ModifiedBy = userId;
                
                await _unitOfWork.Budgets.UpdateAsync(budget);
                await _unitOfWork.CompleteAsync();
                
                var spentAmount = await _unitOfWork.Budgets.GetSpentAmountAsync(
                    userId, budget.CategoryId, budget.Year, budget.Month);
                
                var budgetDto = _mapper.Map<BudgetDto>(budget);
                budgetDto.SpentAmount = spentAmount;
                
                _logger.LogInformation("Budget {BudgetId} updated successfully", id);
                
                return Ok(budgetDto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating budget {Id}", id);
                return StatusCode(500, new { error = "An error occurred while updating budget" });
            }
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteBudget(int id)
        {
            try
            {
                var userId = GetUserId();
                var budget = await _unitOfWork.Budgets.GetByIdAsync(id);
                
                if (budget == null || budget.UserId != userId)
                {
                    return NotFound(new { error = "Budget not found" });
                }
                
                budget.IsActive = false;
                budget.ModifiedAt = DateTime.UtcNow;
                budget.ModifiedBy = userId;
                
                await _unitOfWork.Budgets.UpdateAsync(budget);
                await _unitOfWork.CompleteAsync();
                
                _logger.LogInformation("Budget {BudgetId} deleted successfully", id);
                return Ok(new { message = "Budget deleted successfully" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting budget {Id}", id);
                return StatusCode(500, new { error = "An error occurred while deleting budget" });
            }
        }
    }