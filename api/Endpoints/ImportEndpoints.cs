namespace ProHorizon.TaskPortal.Endpoints;

public static class ImportEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var r = api.MapGroup("/import");

        r.MapPost("/preview", async (HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "IMPORT_DATA");
            if (!ctx.Request.HasFormContentType) throw ApiException.Bad("Please choose an .xlsx file");
            var file = (await ctx.Request.ReadFormAsync()).Files.GetFile("file") ?? throw ApiException.Bad("Please choose an .xlsx file");
            if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) throw ApiException.Bad("Please upload an .xlsx file");
            if (file.Length > 20 * 1024 * 1024) throw ApiException.Bad("File is too large (max 20 MB)");
            ImportPreview preview;
            try { await using var s = file.OpenReadStream(); preview = await ImportService.Parse(db, s); }
            catch (Exception e) when (e is not ApiException) { throw ApiException.Bad($"Could not read workbook: {e.Message}"); }
            var name = Path.GetFileName(file.FileName); if (name.Length > 200) name = name[..200];
            var batch = new ImportBatch { FileName = name, CreatedById = me.Id, Preview = Json.Ser(preview) };
            db.ImportBatches.Add(batch); await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "IMPORT", batch.Id, batch.FileName, "PREVIEW", newValue: preview.Sheets.Select(s => new { sheet = s.Name, rows = s.Total, duplicates = s.Duplicates }));
            return HttpExt.Ok(new { batchId = batch.Id, fileName = batch.FileName, sheets = preview.Sheets, names = preview.Names });
        });

        r.MapGet("/batches", async (HttpContext ctx, AppDb db) =>
        {
            Perms.Require(ctx.U(), "IMPORT_DATA");
            var rows = await db.ImportBatches.AsNoTracking().OrderByDescending(b => b.CreatedAt).Take(30)
                .Select(b => new { b.Id, b.FileName, b.Status, b.Summary, b.CreatedAt, b.CommittedAt }).ToListAsync();
            return HttpExt.Ok(rows.Select(b => new { b.Id, b.FileName, b.Status, summary = Json.Node(b.Summary), b.CreatedAt, b.CommittedAt }));
        });

        r.MapPost("/{id}/commit", async (string id, HttpContext ctx, AppDb db) =>
        {
            var me = ctx.U(); Perms.Require(me, "IMPORT_DATA");
            var bid = HttpExt.IntId(id);
            var b = await Body.Read(ctx.Request);
            var mapping = new Dictionary<string, int?>();
            if (b.Raw("mapping") is JsonObject mo)
                foreach (var (k, v) in mo)
                {
                    var s = v?.ToString();
                    if (string.IsNullOrEmpty(s) || s == "null") mapping[k] = null;
                    else if (int.TryParse(s, out var n) && n > 0) mapping[k] = n;
                    else throw ApiException.Bad($"mapping.{k}: Expected a user id");
                }
            List<string>? sheetKeys = b.Has("sheetKeys") ? b.StrList("sheetKeys") : null;
            var skipUnmapped = b.Bool("skipUnmapped") ?? false;
            var departmentId = b.Int("departmentId", positive: true);
            var batch = await db.ImportBatches.FirstOrDefaultAsync(x => x.Id == bid) ?? throw ApiException.NotFound("Import batch not found");
            if (batch.Status == "COMMITTED") throw ApiException.Bad("This import batch was already committed. Upload the file again to re-check.");
            var preview = JsonSerializer.Deserialize<ImportPreview>(batch.Preview, Json.Opts) ?? new();
            var result = await ImportService.Commit(db, ctx, me, preview, mapping, sheetKeys, skipUnmapped, departmentId);
            batch = await db.ImportBatches.FirstAsync(x => x.Id == bid);
            batch.Status = "COMMITTED"; batch.CommittedAt = DateTime.UtcNow; batch.Summary = Json.Ser(result);
            await db.SaveChangesAsync();
            await Audit.Write(db, ctx, "IMPORT", batch.Id, batch.FileName, "COMMIT", newValue: new { created = result.Created, skippedDuplicates = result.SkippedDuplicates, unmapped = result.UnmappedImported });
            return HttpExt.Ok(result);
        });
    }
}
