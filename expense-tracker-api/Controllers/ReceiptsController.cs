using System.Security.Claims;
using AutoMapper;
using expense_tracker_api.DTOs;
using expense_tracker_api.Models;
using expense_tracker_api.Repositories.Interfaces;
using expense_tracker_api.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace expense_tracker_api.Controllers;

    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class ReceiptsController : ControllerBase
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;
        private readonly ILogger<ReceiptsController> _logger;
        private readonly IOcrService _ocrService;

        public ReceiptsController(
            IUnitOfWork unitOfWork,
            IMapper mapper,
            ILogger<ReceiptsController> logger,
            IOcrService ocrService)
        {
            _unitOfWork = unitOfWork;
            _mapper = mapper;
            _logger = logger;
            _ocrService = ocrService;
        }

        private int GetUserId()
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return userIdClaim != null ? int.Parse(userIdClaim) : 0;
        }

        [HttpGet]
        public async Task<IActionResult> GetReceipts()
        {
            try
            {
                var userId = GetUserId();
                _logger.LogInformation("Getting receipts for user {UserId}", userId);
                
                var receipts = await _unitOfWork.Receipts.GetByUserIdAsync(userId);
                var receiptDtos = _mapper.Map<IEnumerable<ReceiptDto>>(receipts);
                
                return Ok(receiptDtos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting receipts");
                return StatusCode(500, new { error = "An error occurred while fetching receipts" });
            }
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetReceiptById(int id)
        {
            try
            {
                var userId = GetUserId();
                var receipt = await _unitOfWork.Receipts.GetByIdAsync(id);
                
                if (receipt == null || receipt.UserId != userId)
                {
                    return NotFound(new { error = "Receipt not found" });
                }
                
                var receiptDto = _mapper.Map<ReceiptDto>(receipt);
                return Ok(receiptDto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting receipt {Id}", id);
                return StatusCode(500, new { error = "An error occurred while fetching receipt" });
            }
        }

        [HttpPost("upload")]
        public async Task<IActionResult> UploadReceipt(IFormFile file)
        {
            try
            {
                if (file == null || file.Length == 0)
                {
                    return BadRequest(new { error = "No file uploaded" });
                }
                
                var userId = GetUserId();
                _logger.LogInformation("Uploading receipt for user {UserId}, file: {FileName}", 
                    userId, file.FileName);
                
                // Validate file type
                var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".pdf" };
                var fileExtension = Path.GetExtension(file.FileName).ToLowerInvariant();
                
                if (!allowedExtensions.Contains(fileExtension))
                {
                    return BadRequest(new { error = "Invalid file type. Allowed: JPG, PNG, PDF" });
                }
                
                // Validate file size (max 5MB)
                if (file.Length > 5 * 1024 * 1024)
                {
                    return BadRequest(new { error = "File size must be less than 5MB" });
                }
                
                // Convert file to byte array
                using var memoryStream = new MemoryStream();
                await file.CopyToAsync(memoryStream);
                var fileBytes = memoryStream.ToArray();
                
                // Process with OCR
                var ocrResult = await _ocrService.ProcessReceiptImageAsync(fileBytes, file.FileName);
                
                // Save receipt to database
                var receipt = new Receipt
                {
                    UserId = userId,
                    ImageUrl = ocrResult.ImageUrl,
                    OcrText = ocrResult.OcrText,
                    MerchantName = ocrResult.MerchantName,
                    TotalAmount = ocrResult.TotalAmount,
                    ReceiptDate = ocrResult.ReceiptDate,
                    IsProcessed = false,
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = userId,
                    IsActive = true
                };
                
                await _unitOfWork.Receipts.AddAsync(receipt);
                await _unitOfWork.CompleteAsync();
                
                var receiptDto = _mapper.Map<ReceiptDto>(receipt);
                _logger.LogInformation("Receipt uploaded successfully with ID {ReceiptId}", receipt.Id);
                
                return Ok(receiptDto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error uploading receipt");
                return StatusCode(500, new { error = "An error occurred while uploading receipt" });
            }
        }

        [HttpPost("{id}/process")]
        public async Task<IActionResult> ProcessReceipt(int id, [FromBody] ProcessReceiptDto processDto)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    return BadRequest(ModelState);
                }
                
                var userId = GetUserId();
                var receipt = await _unitOfWork.Receipts.GetByIdAsync(id);
                
                if (receipt == null || receipt.UserId != userId)
                {
                    return NotFound(new { error = "Receipt not found" });
                }
                
                if (receipt.IsProcessed)
                {
                    return BadRequest(new { error = "Receipt already processed" });
                }
                
                // Validate category
                var category = await _unitOfWork.Categories.GetByIdAsync(processDto.CategoryId);
                if (category == null || category.UserId != userId || category.Type != "expense")
                {
                    return BadRequest(new { error = "Invalid category" });
                }
                
                // Validate account
                var account = await _unitOfWork.Accounts.GetByIdAsync(processDto.AccountId);
                if (account == null || account.UserId != userId)
                {
                    return BadRequest(new { error = "Invalid account" });
                }
                
                await _unitOfWork.BeginTransactionAsync();
                
                // Create expense from receipt
                var expense = new Expense
                {
                    UserId = userId,
                    CategoryId = processDto.CategoryId,
                    AccountId = processDto.AccountId,
                    ReceiptId = receipt.Id,
                    Amount = receipt.TotalAmount,
                    ExpenseDate = receipt.ReceiptDate,
                    MerchantName = receipt.MerchantName,
                    Note = processDto.Note,
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = userId,
                    IsActive = true
                };
                
                await _unitOfWork.Expenses.AddAsync(expense);
                
                // Update account balance
                account.CurrentBalance -= receipt.TotalAmount;
                await _unitOfWork.Accounts.UpdateAsync(account);
                
                // Mark receipt as processed
                receipt.IsProcessed = true;
                receipt.ModifiedAt = DateTime.UtcNow;
                receipt.ModifiedBy = userId;
                await _unitOfWork.Receipts.UpdateAsync(receipt);
                
                await _unitOfWork.CompleteAsync();
                await _unitOfWork.CommitTransactionAsync();
                
                var expenseDto = _mapper.Map<ExpenseDto>(expense);
                _logger.LogInformation("Receipt {ReceiptId} processed successfully", id);
                
                return Ok(expenseDto);
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _logger.LogError(ex, "Error processing receipt {Id}", id);
                return StatusCode(500, new { error = "An error occurred while processing receipt" });
            }
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteReceipt(int id)
        {
            try
            {
                var userId = GetUserId();
                var receipt = await _unitOfWork.Receipts.GetByIdAsync(id);
                
                if (receipt == null || receipt.UserId != userId)
                {
                    return NotFound(new { error = "Receipt not found" });
                }
                
                receipt.IsActive = false;
                receipt.ModifiedAt = DateTime.UtcNow;
                receipt.ModifiedBy = userId;
                
                await _unitOfWork.Receipts.UpdateAsync(receipt);
                await _unitOfWork.CompleteAsync();
                
                _logger.LogInformation("Receipt {ReceiptId} deleted successfully", id);
                return Ok(new { message = "Receipt deleted successfully" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting receipt {Id}", id);
                return StatusCode(500, new { error = "An error occurred while deleting receipt" });
            }
        }
    }