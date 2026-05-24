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
public class AccountsController : Controller
{
    private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;
        private readonly ILogger<AccountsController> _logger;

        public AccountsController(
            IUnitOfWork unitOfWork,
            IMapper mapper,
            ILogger<AccountsController> logger)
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
        public async Task<IActionResult> GetAccounts()
        {
            try
            {
                var userId = GetUserId();
                _logger.LogInformation("Getting accounts for user {UserId}", userId);
                
                var accounts = await _unitOfWork.Accounts.GetByUserIdAsync(userId);
                var accountDtos = _mapper.Map<IEnumerable<AccountDto>>(accounts);
                
                return Ok(accountDtos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting accounts");
                return StatusCode(500, new { error = "An error occurred while fetching accounts" });
            }
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetAccountById(int id)
        {
            try
            {
                var userId = GetUserId();
                var account = await _unitOfWork.Accounts.GetByIdAsync(id);
                
                if (account == null || account.UserId != userId)
                {
                    return NotFound(new { error = "Account not found" });
                }
                
                var accountDto = _mapper.Map<AccountDto>(account);
                return Ok(accountDto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting account {Id}", id);
                return StatusCode(500, new { error = "An error occurred while fetching account" });
            }
        }

        [HttpPost]
        public async Task<IActionResult> CreateAccount([FromBody] CreateAccountDto createDto)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    return BadRequest(ModelState);
                }
                
                var userId = GetUserId();
                _logger.LogInformation("Creating account for user {UserId}", userId);
                
                var account = _mapper.Map<Account>(createDto);
                account.UserId = userId;
                account.CurrentBalance = createDto.OpeningBalance;
                account.CreatedBy = userId;
                account.CreatedAt = DateTime.UtcNow;
                account.IsActive = true;
                
                await _unitOfWork.Accounts.AddAsync(account);
                await _unitOfWork.CompleteAsync();
                
                var accountDto = _mapper.Map<AccountDto>(account);
                _logger.LogInformation("Account created successfully with ID {AccountId}", account.Id);
                
                return Ok(accountDto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating account");
                return StatusCode(500, new { error = "An error occurred while creating account" });
            }
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateAccount(int id, [FromBody] UpdateAccountDto updateDto)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    return BadRequest(ModelState);
                }
                
                var userId = GetUserId();
                var account = await _unitOfWork.Accounts.GetByIdAsync(id);
                
                if (account == null || account.UserId != userId)
                {
                    return NotFound(new { error = "Account not found" });
                }
                
                _mapper.Map(updateDto, account);
                account.ModifiedAt = DateTime.UtcNow;
                account.ModifiedBy = userId;
                
                // Recalculate current balance if opening balance changed
                if (updateDto.OpeningBalance != account.OpeningBalance)
                {
                    var difference = updateDto.OpeningBalance - account.OpeningBalance;
                    account.CurrentBalance += difference;
                    account.OpeningBalance = updateDto.OpeningBalance;
                }
                
                await _unitOfWork.Accounts.UpdateAsync(account);
                await _unitOfWork.CompleteAsync();
                
                var accountDto = _mapper.Map<AccountDto>(account);
                return Ok(accountDto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating account {Id}", id);
                return StatusCode(500, new { error = "An error occurred while updating account" });
            }
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteAccount(int id)
        {
            try
            {
                var userId = GetUserId();
                var account = await _unitOfWork.Accounts.GetByIdAsync(id);
                
                if (account == null || account.UserId != userId)
                {
                    return NotFound(new { error = "Account not found" });
                }
                
                // Check if account has any transactions
                var expenses = await _unitOfWork.Expenses.GetByUserIdAsync(userId, null, null, null, id);
                var incomes = await _unitOfWork.Incomes.GetByUserIdAsync(userId, null, null, null, id);
                
                if (expenses.Any() || incomes.Any())
                {
                    return BadRequest(new { error = "Cannot delete account with existing transactions" });
                }
                
                account.IsActive = false;
                account.ModifiedAt = DateTime.UtcNow;
                account.ModifiedBy = userId;
                
                await _unitOfWork.Accounts.UpdateAsync(account);
                await _unitOfWork.CompleteAsync();
                
                _logger.LogInformation("Account {AccountId} deleted successfully", id);
                return Ok(new { message = "Account deleted successfully" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting account {Id}", id);
                return StatusCode(500, new { error = "An error occurred while deleting account" });
            }
        }
}