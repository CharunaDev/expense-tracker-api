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
public class IncomesController : Controller
{
    private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;
        private readonly ILogger<IncomesController> _logger;

        public IncomesController(
            IUnitOfWork unitOfWork,
            IMapper mapper,
            ILogger<IncomesController> logger)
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
        public async Task<IActionResult> GetIncomes(
            [FromQuery] DateTime? startDate,
            [FromQuery] DateTime? endDate,
            [FromQuery] int? categoryId,
            [FromQuery] int? accountId)
        {
            try
            {
                var userId = GetUserId();
                _logger.LogInformation("Getting incomes for user {UserId}", userId);
                
                var incomes = await _unitOfWork.Incomes.GetByUserIdAsync(
                    userId, startDate, endDate, categoryId, accountId);
                
                var incomeDtos = _mapper.Map<IEnumerable<IncomeDto>>(incomes);
                return Ok(incomeDtos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting incomes");
                return StatusCode(500, new { error = "An error occurred while fetching incomes" });
            }
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetIncomeById(int id)
        {
            try
            {
                var userId = GetUserId();
                var income = await _unitOfWork.Incomes.GetByIdAsync(id);
                
                if (income == null || income.UserId != userId)
                {
                    return NotFound(new { error = "Income not found" });
                }
                
                var incomeDto = _mapper.Map<IncomeDto>(income);
                return Ok(incomeDto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting income {Id}", id);
                return StatusCode(500, new { error = "An error occurred while fetching income" });
            }
        }

        [HttpPost]
        public async Task<IActionResult> CreateIncome([FromBody] CreateIncomeDto createDto)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    return BadRequest(ModelState);
                }
                
                var userId = GetUserId();
                _logger.LogInformation("Creating income for user {UserId}", userId);
                
                // Validate category belongs to user
                var category = await _unitOfWork.Categories.GetByIdAsync(createDto.CategoryId);
                if (category == null || category.UserId != userId || category.Type != "income")
                {
                    return BadRequest(new { error = "Invalid category" });
                }
                
                // Validate account belongs to user
                var account = await _unitOfWork.Accounts.GetByIdAsync(createDto.AccountId);
                if (account == null || account.UserId != userId)
                {
                    return BadRequest(new { error = "Invalid account" });
                }
                
                await _unitOfWork.BeginTransactionAsync();
                
                var income = _mapper.Map<Income>(createDto);
                income.UserId = userId;
                income.CreatedBy = userId;
                income.CreatedAt = DateTime.UtcNow;
                income.IsActive = true;
                
                await _unitOfWork.Incomes.AddAsync(income);
                
                // Update account balance
                account.CurrentBalance += createDto.Amount;
                await _unitOfWork.Accounts.UpdateAsync(account);
                
                await _unitOfWork.CompleteAsync();
                await _unitOfWork.CommitTransactionAsync();
                
                var incomeDto = _mapper.Map<IncomeDto>(income);
                _logger.LogInformation("Income created successfully with ID {IncomeId}", income.Id);
                
                return Ok(incomeDto);
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _logger.LogError(ex, "Error creating income");
                return StatusCode(500, new { error = "An error occurred while creating income" });
            }
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateIncome(int id, [FromBody] UpdateIncomeDto updateDto)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    return BadRequest(ModelState);
                }
                
                var userId = GetUserId();
                var income = await _unitOfWork.Incomes.GetByIdAsync(id);
                
                if (income == null || income.UserId != userId)
                {
                    return NotFound(new { error = "Income not found" });
                }
                
                // Validate new category
                var category = await _unitOfWork.Categories.GetByIdAsync(updateDto.CategoryId);
                if (category == null || category.UserId != userId || category.Type != "income")
                {
                    return BadRequest(new { error = "Invalid category" });
                }
                
                // Validate new account
                var newAccount = await _unitOfWork.Accounts.GetByIdAsync(updateDto.AccountId);
                if (newAccount == null || newAccount.UserId != userId)
                {
                    return BadRequest(new { error = "Invalid account" });
                }
                
                await _unitOfWork.BeginTransactionAsync();
                
                // Reverse old amount from old account
                var oldAccount = await _unitOfWork.Accounts.GetByIdAsync(income.AccountId);
                if (oldAccount != null)
                {
                    oldAccount.CurrentBalance -= income.Amount;
                    await _unitOfWork.Accounts.UpdateAsync(oldAccount);
                }
                
                // Update income
                _mapper.Map(updateDto, income);
                income.ModifiedAt = DateTime.UtcNow;
                income.ModifiedBy = userId;
                
                await _unitOfWork.Incomes.UpdateAsync(income);
                
                // Apply new amount to new account
                newAccount.CurrentBalance += updateDto.Amount;
                await _unitOfWork.Accounts.UpdateAsync(newAccount);
                
                await _unitOfWork.CompleteAsync();
                await _unitOfWork.CommitTransactionAsync();
                
                var incomeDto = _mapper.Map<IncomeDto>(income);
                return Ok(incomeDto);
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _logger.LogError(ex, "Error updating income {Id}", id);
                return StatusCode(500, new { error = "An error occurred while updating income" });
            }
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteIncome(int id)
        {
            try
            {
                var userId = GetUserId();
                var income = await _unitOfWork.Incomes.GetByIdAsync(id);
                
                if (income == null || income.UserId != userId)
                {
                    return NotFound(new { error = "Income not found" });
                }
                
                await _unitOfWork.BeginTransactionAsync();
                
                // Reverse amount from account
                var account = await _unitOfWork.Accounts.GetByIdAsync(income.AccountId);
                if (account != null)
                {
                    account.CurrentBalance -= income.Amount;
                    await _unitOfWork.Accounts.UpdateAsync(account);
                }
                
                income.IsActive = false;
                income.ModifiedAt = DateTime.UtcNow;
                income.ModifiedBy = userId;
                
                await _unitOfWork.Incomes.UpdateAsync(income);
                await _unitOfWork.CompleteAsync();
                await _unitOfWork.CommitTransactionAsync();
                
                _logger.LogInformation("Income {IncomeId} deleted successfully", id);
                return Ok(new { message = "Income deleted successfully" });
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _logger.LogError(ex, "Error deleting income {Id}", id);
                return StatusCode(500, new { error = "An error occurred while deleting income" });
            }
        }
}