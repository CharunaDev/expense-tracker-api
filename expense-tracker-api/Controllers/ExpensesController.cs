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
public class ExpensesController : Controller
{
private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;
        private readonly ILogger<ExpensesController> _logger;

        public ExpensesController(
            IUnitOfWork unitOfWork,
            IMapper mapper,
            ILogger<ExpensesController> logger)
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
        public async Task<IActionResult> GetExpenses(
            [FromQuery] DateTime? startDate,
            [FromQuery] DateTime? endDate,
            [FromQuery] int? categoryId,
            [FromQuery] int? accountId)
        {
            try
            {
                var userId = GetUserId();
                _logger.LogInformation("Getting expenses for user {UserId}", userId);
                
                var expenses = await _unitOfWork.Expenses.GetByUserIdAsync(
                    userId, startDate, endDate, categoryId, accountId);
                
                var expenseDtos = _mapper.Map<IEnumerable<ExpenseDto>>(expenses);
                return Ok(expenseDtos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting expenses");
                return StatusCode(500, new { error = "An error occurred while fetching expenses" });
            }
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetExpenseById(int id)
        {
            try
            {
                var userId = GetUserId();
                var expense = await _unitOfWork.Expenses.GetByIdAsync(id);
                
                if (expense == null || expense.UserId != userId)
                {
                    return NotFound(new { error = "Expense not found" });
                }
                
                var expenseDto = _mapper.Map<ExpenseDto>(expense);
                return Ok(expenseDto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting expense {Id}", id);
                return StatusCode(500, new { error = "An error occurred while fetching expense" });
            }
        }

        [HttpPost]
        public async Task<IActionResult> CreateExpense([FromBody] CreateExpenseDto createDto)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    return BadRequest(ModelState);
                }
                
                var userId = GetUserId();
                _logger.LogInformation("Creating expense for user {UserId}", userId);
                
                // Validate category belongs to user
                var category = await _unitOfWork.Categories.GetByIdAsync(createDto.CategoryId);
                if (category == null || category.UserId != userId || category.Type != "expense")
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
                
                var expense = _mapper.Map<Expense>(createDto);
                expense.UserId = userId;
                expense.CreatedBy = userId;
                expense.CreatedAt = DateTime.UtcNow;
                expense.IsActive = true;
                
                await _unitOfWork.Expenses.AddAsync(expense);
                
                // Update account balance
                account.CurrentBalance -= createDto.Amount;
                await _unitOfWork.Accounts.UpdateAsync(account);
                
                await _unitOfWork.CompleteAsync();
                await _unitOfWork.CommitTransactionAsync();
                
                var expenseDto = _mapper.Map<ExpenseDto>(expense);
                _logger.LogInformation("Expense created successfully with ID {ExpenseId}", expense.Id);
                
                return Ok(expenseDto);
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _logger.LogError(ex, "Error creating expense");
                return StatusCode(500, new { error = "An error occurred while creating expense" });
            }
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateExpense(int id, [FromBody] UpdateExpenseDto updateDto)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    return BadRequest(ModelState);
                }
                
                var userId = GetUserId();
                var expense = await _unitOfWork.Expenses.GetByIdAsync(id);
                
                if (expense == null || expense.UserId != userId)
                {
                    return NotFound(new { error = "Expense not found" });
                }
                
                // Validate new category
                var category = await _unitOfWork.Categories.GetByIdAsync(updateDto.CategoryId);
                if (category == null || category.UserId != userId || category.Type != "expense")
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
                var oldAccount = await _unitOfWork.Accounts.GetByIdAsync(expense.AccountId);
                if (oldAccount != null)
                {
                    oldAccount.CurrentBalance += expense.Amount;
                    await _unitOfWork.Accounts.UpdateAsync(oldAccount);
                }
                
                // Update expense
                _mapper.Map(updateDto, expense);
                expense.ModifiedAt = DateTime.UtcNow;
                expense.ModifiedBy = userId;
                
                await _unitOfWork.Expenses.UpdateAsync(expense);
                
                // Apply new amount to new account
                newAccount.CurrentBalance -= updateDto.Amount;
                await _unitOfWork.Accounts.UpdateAsync(newAccount);
                
                await _unitOfWork.CompleteAsync();
                await _unitOfWork.CommitTransactionAsync();
                
                var expenseDto = _mapper.Map<ExpenseDto>(expense);
                return Ok(expenseDto);
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _logger.LogError(ex, "Error updating expense {Id}", id);
                return StatusCode(500, new { error = "An error occurred while updating expense" });
            }
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteExpense(int id)
        {
            try
            {
                var userId = GetUserId();
                var expense = await _unitOfWork.Expenses.GetByIdAsync(id);
                
                if (expense == null || expense.UserId != userId)
                {
                    return NotFound(new { error = "Expense not found" });
                }
                
                await _unitOfWork.BeginTransactionAsync();
                
                // Reverse amount from account
                var account = await _unitOfWork.Accounts.GetByIdAsync(expense.AccountId);
                if (account != null)
                {
                    account.CurrentBalance += expense.Amount;
                    await _unitOfWork.Accounts.UpdateAsync(account);
                }
                
                expense.IsActive = false;
                expense.ModifiedAt = DateTime.UtcNow;
                expense.ModifiedBy = userId;
                
                await _unitOfWork.Expenses.UpdateAsync(expense);
                await _unitOfWork.CompleteAsync();
                await _unitOfWork.CommitTransactionAsync();
                
                _logger.LogInformation("Expense {ExpenseId} deleted successfully", id);
                return Ok(new { message = "Expense deleted successfully" });
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _logger.LogError(ex, "Error deleting expense {Id}", id);
                return StatusCode(500, new { error = "An error occurred while deleting expense" });
            }
        }
}