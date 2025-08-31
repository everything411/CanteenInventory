using Microsoft.EntityFrameworkCore;
using ClosedXML.Excel;

// 数据模型定义
public class Ingredient
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public decimal MinimumStock { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    
    public List<StockIn> StockIns { get; set; } = new();
    public List<StockOut> StockOuts { get; set; } = new();
}

public class StockIn
{
    public int Id { get; set; }
    public int IngredientId { get; set; }
    public Ingredient Ingredient { get; set; } = null!;
    public decimal Quantity { get; set; }
    public DateTime OperationDate { get; set; } = DateTime.Now;
    public string Notes { get; set; } = string.Empty;
}

public class StockOut
{
    public int Id { get; set; }
    public int IngredientId { get; set; }
    public Ingredient Ingredient { get; set; } = null!;
    public decimal Quantity { get; set; }
    public DateTime OperationDate { get; set; } = DateTime.Now;
    public string Notes { get; set; } = string.Empty;
}

public class Inventory
{
    public int Id { get; set; }
    public int IngredientId { get; set; }
    public Ingredient Ingredient { get; set; } = null!;
    public decimal Quantity { get; set; }
    public DateTime LastUpdated { get; set; } = DateTime.Now;
}

public class StockDto
{
    public int Id { get; set; }
    public int IngredientId { get; set; }
    public string IngredientName { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public DateTime OperationDate { get; set; }
    public string Notes { get; set; } = string.Empty;
}

// 数据库上下文
public class InventoryDbContext : DbContext
{
    public DbSet<Ingredient> Ingredients { get; set; }
    public DbSet<StockIn> StockIns { get; set; }
    public DbSet<StockOut> StockOuts { get; set; }
    public DbSet<Inventory> Inventories { get; set; }

    public InventoryDbContext(DbContextOptions<InventoryDbContext> options) : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StockIn>()
            .HasOne(si => si.Ingredient)
            .WithMany(i => i.StockIns)
            .HasForeignKey(si => si.IngredientId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<StockOut>()
            .HasOne(so => so.Ingredient)
            .WithMany(i => i.StockOuts)
            .HasForeignKey(so => so.IngredientId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Inventory>()
            .HasOne(i => i.Ingredient)
            .WithMany()
            .HasForeignKey(i => i.IngredientId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}



// 响应模型
public class ApiResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public object? Data { get; set; }

    public static ApiResponse Ok(object? data = null) => new() { Success = true, Data = data };
    public static ApiResponse Fail(string message) => new() { Success = false, Message = message };
}


// 主程序
public class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // 配置SQLite数据库
        builder.Services.AddDbContext<InventoryDbContext>(options =>
            options.UseSqlite("Data Source=inventory.db"));

        // 注册库存服务
        builder.Services.AddScoped<InventoryService>();

        var app = builder.Build();

        // 确保数据库创建
        using (var scope = app.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            dbContext.Database.EnsureCreated();
            
            // 添加一些示例数据
            if (!dbContext.Ingredients.Any())
            {
                dbContext.Ingredients.AddRange(
                    new Ingredient { Name = "大米", Unit = "kg", MinimumStock = 50 },
                    new Ingredient { Name = "面粉", Unit = "kg", MinimumStock = 30 },
                    new Ingredient { Name = "食用油", Unit = "桶", MinimumStock = 10 },
                    new Ingredient { Name = "鸡蛋", Unit = "个", MinimumStock = 200 }
                );
                dbContext.SaveChanges();
            }
        }

        // 食材管理端点
        app.MapGet("/api/ingredients", async (InventoryDbContext context) =>
        {
            var ingredients = await context.Ingredients.ToListAsync();
            return ApiResponse.Ok(ingredients);
        });

        app.MapPost("/api/ingredients", async (Ingredient ingredient, InventoryDbContext context) =>
        {
            context.Ingredients.Add(ingredient);
            await context.SaveChangesAsync();
            return ApiResponse.Ok(ingredient);
        });

        app.MapPut("/api/ingredients/{id}", async (int id, Ingredient updatedIngredient, InventoryDbContext context) =>
        {
            var ingredient = await context.Ingredients.FindAsync(id);
            if (ingredient == null) return ApiResponse.Fail("食材不存在");
            
            ingredient.Name = updatedIngredient.Name;
            ingredient.Unit = updatedIngredient.Unit;
            ingredient.MinimumStock = updatedIngredient.MinimumStock;
            
            await context.SaveChangesAsync();
            return ApiResponse.Ok();
        });

        app.MapDelete("/api/ingredients/{id}", async (int id, InventoryDbContext context, InventoryService service) =>
        {
            var ingredient = await context.Ingredients.FindAsync(id);
            if (ingredient == null) return ApiResponse.Fail("食材不存在");
            
            // 检查是否有出入库记录
            bool hasRecords = await service.HasInventoryRecords(id);
            if (hasRecords)
            {
                return ApiResponse.Fail("该食材已有出入库记录，无法删除");
            }
            
            context.Ingredients.Remove(ingredient);
            await context.SaveChangesAsync();
            return ApiResponse.Ok();
        });

        // 库存管理端点
        app.MapGet("/api/inventory", async (InventoryService service) =>
        {
            var inventory = await service.GetInventoryList();
            return ApiResponse.Ok(inventory);
        });

        app.MapPost("/api/stock-in", async (StockIn stockIn, InventoryService service) =>
        {
            var result = await service.StockIn(stockIn);
            return result ? ApiResponse.Ok() : ApiResponse.Fail("入库操作失败");
        });

        app.MapPost("/api/stock-out", async (StockOut stockOut, InventoryService service) =>
        {
            var result = await service.StockOut(stockOut);
            return result ? ApiResponse.Ok() : ApiResponse.Fail("出库操作失败或库存不足");
        });

        app.MapGet("/api/stock-ins", async (DateTime? startDate, DateTime? endDate, InventoryService service) =>
        {
            var records = await service.GetStockInRecords(startDate, endDate);
            return ApiResponse.Ok(records);
        });

        app.MapGet("/api/stock-outs", async (DateTime? startDate, DateTime? endDate, InventoryService service) =>
        {
            var records = await service.GetStockOutRecords(startDate, endDate);
            return ApiResponse.Ok(records);
        });

        // 获取库存预警（低于最低库存的食材）
        app.MapGet("/api/inventory/alerts", async (InventoryDbContext context) =>
        {
            var alerts = await context.Inventories
                .Include(i => i.Ingredient)
                .Where(i => i.Quantity <= i.Ingredient.MinimumStock)
                .ToListAsync();
                
            return ApiResponse.Ok(alerts);
        });

        // 获取食材详情（包含库存信息）
        app.MapGet("/api/ingredients/{id}/detail", async (int id, InventoryDbContext context) =>
        {
            var ingredient = await context.Ingredients.FindAsync(id);
            if (ingredient == null) return ApiResponse.Fail("食材不存在");
            
            var inventory = await context.Inventories
                .FirstOrDefaultAsync(i => i.IngredientId == id);
                
            var stockIns = await context.StockIns
                .Where(si => si.IngredientId == id)
                .OrderByDescending(si => si.OperationDate)
                .Take(10)
                .ToListAsync();
                
            var stockOuts = await context.StockOuts
                .Where(so => so.IngredientId == id)
                .OrderByDescending(so => so.OperationDate)
                .Take(10)
                .ToListAsync();
                
            var result = new
            {
                Ingredient = ingredient,
                CurrentStock = inventory?.Quantity ?? 0,
                RecentStockIns = stockIns,
                RecentStockOuts = stockOuts
            };
            
            return ApiResponse.Ok(result);
        });

        // 添加入库记录删除端点
        app.MapDelete("/api/stock-ins/{id}", async (int id, InventoryService service) =>
        {
            var result = await service.DeleteStockInRecord(id);
            return result == "success" ? ApiResponse.Ok() : ApiResponse.Fail(result);
        });

        // 添加出库记录删除端点
        app.MapDelete("/api/stock-outs/{id}", async (int id, InventoryService service) =>
        {
            var result = await service.DeleteStockOutRecord(id);
            return result == "success" ? ApiResponse.Ok() : ApiResponse.Fail(result);
        });


        // Excel导出端点
        app.MapGet("/api/export/inventory", async (InventoryService inventoryService) =>
        {
            try
            {
                var inventoryList = await inventoryService.GetInventoryList();
                var excelData = inventoryService.ExportInventoryToExcel(inventoryList);
                
                return Results.File(excelData,
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    $"库存报表_{DateTime.Now:yyyyMMddHHmmss}.xlsx");
            }
            catch (Exception ex)
            {
                return Results.BadRequest(ApiResponse.Fail($"导出失败: {ex.Message}"));
            }
        });

        app.MapGet("/api/export/stock-ins", async (DateTime? startDate, DateTime? endDate, InventoryService inventoryService) =>
        {
            try
            {
                var records = await inventoryService.GetStockInRecords(startDate, endDate);
                var excelData = inventoryService.ExportStockRecordsToExcel(records.Cast<object>().ToList(), "入库");
                
                return Results.File(excelData, 
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", 
                    $"入库记录_{DateTime.Now:yyyyMMddHHmmss}.xlsx");
            }
            catch (Exception ex)
            {
                return Results.BadRequest(ApiResponse.Fail($"导出失败: {ex.Message}"));
            }
        });

        app.MapGet("/api/export/stock-outs", async (DateTime? startDate, DateTime? endDate, InventoryService inventoryService) =>
        {
            try
            {
                var records = await inventoryService.GetStockOutRecords(startDate, endDate);
                var excelData = inventoryService.ExportStockRecordsToExcel(records.Cast<object>().ToList(), "出库");
                
                return Results.File(excelData, 
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", 
                    $"出库记录_{DateTime.Now:yyyyMMddHHmmss}.xlsx");
            }
            catch (Exception ex)
            {
                return Results.BadRequest(ApiResponse.Fail($"导出失败: {ex.Message}"));
            }
        });

        app.MapGet("/api/export/alerts", async (InventoryDbContext context, InventoryService inventoryService) =>
        {
            try
            {
                var alerts = await context.Inventories
                    .Include(i => i.Ingredient)
                    .Where(i => i.Quantity <= i.Ingredient.MinimumStock)
                    .ToListAsync();
                    
                var excelData = inventoryService.ExportInventoryToExcel(alerts);
                
                return Results.File(excelData, 
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", 
                    $"库存预警_{DateTime.Now:yyyyMMddHHmmss}.xlsx");
            }
            catch (Exception ex)
            {
                return Results.BadRequest(ApiResponse.Fail($"导出失败: {ex.Message}"));
            }
        });


        app.UseStaticFiles();
        app.Run();
    }
}



// 库存服务
public class InventoryService
{
    private readonly InventoryDbContext _context;

    public InventoryService(InventoryDbContext context)
    {
        _context = context;
    }

    public async Task<bool> StockIn(StockIn stockIn)
    {
        try
        {
            var ingredient = await _context.Ingredients.FindAsync(stockIn.IngredientId);
            if (ingredient == null)
                return false;

            _context.StockIns.Add(stockIn);
            
            var inventory = await _context.Inventories
                .FirstOrDefaultAsync(i => i.IngredientId == stockIn.IngredientId);
                
            if (inventory == null)
            {
                inventory = new Inventory
                {
                    IngredientId = stockIn.IngredientId,
                    Quantity = stockIn.Quantity,
                    LastUpdated = DateTime.Now
                };
                _context.Inventories.Add(inventory);
            }
            else
            {
                inventory.Quantity += stockIn.Quantity;
                inventory.LastUpdated = DateTime.Now;
            }
            
            await _context.SaveChangesAsync();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task<bool> StockOut(StockOut stockOut)
    {
        try
        {
            var ingredient = await _context.Ingredients.FindAsync(stockOut.IngredientId);
            if (ingredient == null)
                return false;

            var inventory = await _context.Inventories
                .FirstOrDefaultAsync(i => i.IngredientId == stockOut.IngredientId);
                
            if (inventory == null || inventory.Quantity < stockOut.Quantity)
                return false;

            _context.StockOuts.Add(stockOut);
            
            inventory.Quantity -= stockOut.Quantity;
            inventory.LastUpdated = DateTime.Now;
            
            await _context.SaveChangesAsync();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task<List<Inventory>> GetInventoryList()
    {
        return await _context.Inventories
            .Include(i => i.Ingredient)
            .ToListAsync();
    }

    public async Task<List<StockDto>> GetStockInRecords(DateTime? startDate, DateTime? endDate)
    {
        var query = _context.StockIns
            .Include(si => si.Ingredient)
            .AsQueryable();

        if (startDate.HasValue)
            query = query.Where(si => si.OperationDate >= startDate.Value);

        if (endDate.HasValue)
            query = query.Where(si => si.OperationDate <= endDate.Value);

        var records = await query.OrderByDescending(si => si.OperationDate).ToListAsync();

        return records.Select(si => new StockDto
        {
            Id = si.Id,
            IngredientId = si.IngredientId,
            IngredientName = si.Ingredient.Name,
            Unit = si.Ingredient.Unit,
            Quantity = si.Quantity,
            OperationDate = si.OperationDate,
            Notes = si.Notes
        }).ToList();
    }

    public async Task<List<StockDto>> GetStockOutRecords(DateTime? startDate, DateTime? endDate)
    {
        var query = _context.StockOuts
            .Include(so => so.Ingredient)
            .AsQueryable();

        if (startDate.HasValue)
            query = query.Where(so => so.OperationDate >= startDate.Value);

        if (endDate.HasValue)
            query = query.Where(so => so.OperationDate <= endDate.Value);

        var records = await query.OrderByDescending(so => so.OperationDate).ToListAsync();

        return records.Select(so => new StockDto
        {
            Id = so.Id,
            IngredientId = so.IngredientId,
            IngredientName = so.Ingredient.Name,
            Unit = so.Ingredient.Unit,
            Quantity = so.Quantity,
            OperationDate = so.OperationDate,
            Notes = so.Notes
        }).ToList();
    }

    // 检查食材是否有出入库记录
    public async Task<bool> HasInventoryRecords(int ingredientId)
    {
        var hasStockIn = await _context.StockIns.AnyAsync(si => si.IngredientId == ingredientId);
        var hasStockOut = await _context.StockOuts.AnyAsync(so => so.IngredientId == ingredientId);
        var hasInventory = await _context.Inventories.AnyAsync(i => i.IngredientId == ingredientId && i.Quantity > 0);
        
        return hasStockIn || hasStockOut || hasInventory;
    }

    // 在 InventoryService 类中添加以下方法
    public async Task<string> DeleteStockInRecord(int recordId)
    {
        try
        {
            var stockIn = await _context.StockIns
                .Include(si => si.Ingredient)
                .FirstOrDefaultAsync(si => si.Id == recordId);
                
            if (stockIn == null)
                return "入库记录不存在";

            // 检查库存是否足够回滚
            var inventory = await _context.Inventories
                .FirstOrDefaultAsync(i => i.IngredientId == stockIn.IngredientId);
                
            if (inventory == null || inventory.Quantity < stockIn.Quantity)
                return "库存不足，无法删除该入库记录";

            // 回滚库存
            inventory.Quantity -= stockIn.Quantity;
            inventory.LastUpdated = DateTime.Now;

            // 删除记录
            _context.StockIns.Remove(stockIn);
            await _context.SaveChangesAsync();

            return "success";
        }
        catch (Exception ex)
        {
            return $"删除入库记录失败: {ex.Message}";
        }
    }

    public async Task<string> DeleteStockOutRecord(int recordId)
    {
        try
        {
            var stockOut = await _context.StockOuts
                .Include(so => so.Ingredient)
                .FirstOrDefaultAsync(so => so.Id == recordId);
                
            if (stockOut == null)
                return "出库记录不存在";

            // 恢复库存
            var inventory = await _context.Inventories
                .FirstOrDefaultAsync(i => i.IngredientId == stockOut.IngredientId);
                
            if (inventory == null)
            {
                inventory = new Inventory
                {
                    IngredientId = stockOut.IngredientId,
                    Quantity = stockOut.Quantity,
                    LastUpdated = DateTime.Now
                };
                _context.Inventories.Add(inventory);
            }
            else
            {
                inventory.Quantity += stockOut.Quantity;
                inventory.LastUpdated = DateTime.Now;
            }

            // 删除记录
            _context.StockOuts.Remove(stockOut);
            await _context.SaveChangesAsync();

            return "success";
        }
        catch (Exception ex)
        {
            return $"删除出库记录失败: {ex.Message}";
        }
    }


    public byte[] ExportInventoryToExcel(List<Inventory> inventoryList)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("库存报表");

        // 设置标题
        worksheet.Cell(1, 1).Value = "食材库存报表";
        worksheet.Cell(1, 1).Style.Font.Bold = true;
        worksheet.Cell(1, 1).Style.Font.FontSize = 16;
        worksheet.Range(1, 1, 1, 6).Merge();

        // 设置表头
        var headers = new[] { "食材名称", "单位", "当前库存", "最低库存", "状态", "最后更新" };
        for (int i = 0; i < headers.Length; i++)
        {
            worksheet.Cell(3, i + 1).Value = headers[i];
            worksheet.Cell(3, i + 1).Style.Font.Bold = true;
            worksheet.Cell(3, i + 1).Style.Fill.BackgroundColor = XLColor.LightGray;
        }

        // 填充数据
        int row = 4;
        foreach (var item in inventoryList)
        {
            worksheet.Cell(row, 1).Value = item.Ingredient.Name;
            worksheet.Cell(row, 2).Value = item.Ingredient.Unit;
            worksheet.Cell(row, 3).Value = item.Quantity;
            worksheet.Cell(row, 4).Value = item.Ingredient.MinimumStock;
            
            // 状态列
            var statusCell = worksheet.Cell(row, 5);
            if (item.Quantity == 0)
            {
                statusCell.Value = "缺货";
                statusCell.Style.Font.FontColor = XLColor.Red;
            }
            else if (item.Quantity <= item.Ingredient.MinimumStock)
            {
                statusCell.Value = "库存不足";
                statusCell.Style.Font.FontColor = XLColor.Orange;
            }
            else
            {
                statusCell.Value = "正常";
                statusCell.Style.Font.FontColor = XLColor.Green;
            }
            
            worksheet.Cell(row, 6).Value = item.LastUpdated.ToString("yyyy-MM-dd HH:mm");
            
            row++;
        }

        // 设置列宽
        worksheet.Columns().AdjustToContents();

        // 添加边框
        var dataRange = worksheet.Range(3, 1, row - 1, 6);
        dataRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        dataRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public byte[] ExportStockRecordsToExcel(List<object> records, string recordType)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add(recordType + "记录");

        // 设置标题
        worksheet.Cell(1, 1).Value = $"{recordType}记录报表";
        worksheet.Cell(1, 1).Style.Font.Bold = true;
        worksheet.Cell(1, 1).Style.Font.FontSize = 16;
        worksheet.Range(1, 1, 1, 5).Merge();

        // 设置表头
        var headers = recordType == "入库" 
            ? new[] { "食材名称", "数量", "操作时间", "备注" }
            : new[] { "食材名称", "数量", "操作时间", "备注" };
            
        for (int i = 0; i < headers.Length; i++)
        {
            worksheet.Cell(3, i + 1).Value = headers[i];
            worksheet.Cell(3, i + 1).Style.Font.Bold = true;
            worksheet.Cell(3, i + 1).Style.Fill.BackgroundColor = XLColor.LightGray;
        }

        // 填充数据
        int row = 4;
        foreach (var record in records)
        {
            if (record is StockDto stock)
            {
                worksheet.Cell(row, 1).Value = stock.IngredientName;
                worksheet.Cell(row, 2).Value = stock.Quantity;
                worksheet.Cell(row, 3).Value = stock.OperationDate.ToString("yyyy-MM-dd HH:mm");
                worksheet.Cell(row, 4).Value = stock.Notes;
            }
            row++;
        }

        // 设置列宽
        worksheet.Columns().AdjustToContents();

        // 添加边框
        var dataRange = worksheet.Range(3, 1, row - 1, 4);
        dataRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        dataRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

}

