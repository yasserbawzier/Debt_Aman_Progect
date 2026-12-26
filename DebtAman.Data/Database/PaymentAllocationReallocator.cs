using Microsoft.Data.Sqlite;

namespace DebtAman.Data.Database;

/// <summary>
/// أداة مساعدة مشتركة في طبقة البيانات لإعادة توزيع المبالغ غير الموزّعة في سندات قبض العميل
/// على فواتيره المفتوحة من الأقدم إلى الأحدث (FIFO) داخل نفس المعاملة (Transaction).
/// يستخدمها كل من InvoiceRepository وPaymentBondRepository لتجنّب تكرار الكود (DRY).
/// </summary>
internal static class PaymentAllocationReallocator
{
    // استعلام جلب سندات القبض النشطة للعميل التي تحتوي مبلغًا غير موزّع (الأقدم أولًا).
    private const string SelectBondsWithUnallocatedAmountSql = """
        SELECT
            pb."id",
            pb."Amount" - COALESCE((SELECT SUM(pa."AllocatedAmount") FROM "PaymentAllocations" pa WHERE pa."PaymentBondId" = pb."id" AND pa."IsDeleted" = 0), 0) AS "UnallocatedAmount"
        FROM "PaymentBonds" pb
        WHERE pb."IsDeleted" = 0
          AND pb."CustomerId" = @customerId
          AND pb."Amount" > COALESCE((SELECT SUM(pa."AllocatedAmount") FROM "PaymentAllocations" pa WHERE pa."PaymentBondId" = pb."id" AND pa."IsDeleted" = 0), 0)
        ORDER BY pb."IssueDate" ASC, pb."BondNumber" ASC;
        """;

    // استعلام جلب الفواتير النشطة للعميل غير المسدّدة بالكامل (الأقدم أولًا).
    private const string SelectOpenInvoicesForAllocationSql = """
        SELECT
            i."id",
            i."Total" - COALESCE((SELECT SUM(pa."AllocatedAmount") FROM "PaymentAllocations" pa WHERE pa."InvoiceId" = i."id" AND pa."IsDeleted" = 0), 0) AS "RemainingAmount"
        FROM "Invoices" i
        WHERE i."IsDeleted" = 0
          AND i."CustomerId" = @customerId
          AND i."Total" > COALESCE((SELECT SUM(pa."AllocatedAmount") FROM "PaymentAllocations" pa WHERE pa."InvoiceId" = i."id" AND pa."IsDeleted" = 0), 0)
        ORDER BY i."IssueDate" ASC, i."InvoiceNumber" ASC;
        """;

    // استعلام زيادة مبلغ توزيع نشط قائم بين نفس السند ونفس الفاتورة (لمنع التكرار).
    private const string IncrementExistingAllocationSql = """
        UPDATE "PaymentAllocations"
        SET "AllocatedAmount" = "AllocatedAmount" + @amount
        WHERE "PaymentBondId" = @bondId AND "InvoiceId" = @invoiceId AND "IsDeleted" = 0;
        """;

    // استعلام إضافة سجل توزيع جديد في جدول PaymentAllocations.
    private const string InsertAllocationSql = """
        INSERT INTO "PaymentAllocations" ("id", "PaymentBondId", "InvoiceId", "AllocatedAmount", "IsDeleted")
        VALUES (@id, @bondId, @invoiceId, @amount, 0);
        """;

    // استعلام حذف جميع التوزيعات النشطة لعميل محدد تمهيدًا لإعادة حساب توزيع FIFO من الصفر.
    private const string DeleteActiveCustomerAllocationsSql = """
        DELETE FROM "PaymentAllocations"
        WHERE "IsDeleted" = 0
          AND ("InvoiceId" IN (SELECT "id" FROM "Invoices" WHERE "CustomerId" = @customerId)
            OR "PaymentBondId" IN (SELECT "id" FROM "PaymentBonds" WHERE "CustomerId" = @customerId));
        """;

    /// <summary>
    /// يحذف جميع توزيعات السداد النشطة للعميل ثم يعيد توزيع سندات قبضه النشطة على فواتيره النشطة (FIFO)
    /// داخل نفس المعاملة (Transaction). يُستخدم عند تعديل مبلغ أو تاريخ فاتورة أو سند قبض.
    /// </summary>
    public static async Task ResetAndReallocateCustomerAsync(SqliteTransaction transaction, string customerId)
    {
        await using var deleteCommand = transaction.Connection!.CreateCommand();
        deleteCommand.Transaction = transaction;
        deleteCommand.CommandText = DeleteActiveCustomerAllocationsSql;
        deleteCommand.Parameters.AddWithValue("@customerId", customerId);
        await deleteCommand.ExecuteNonQueryAsync();

        await ReallocateAsync(transaction, customerId);
    }

    /// <summary>
    /// يوزّع أي مبلغ غير موزّع في سندات قبض العميل النشطة على فواتيره المفتوحة (الأقدم أولًا) داخل المعاملة الحالية.
    /// </summary>
    /// <param name="transaction">المعاملة المفتوحة حاليًا في SQLite.</param>
    /// <param name="customerId">معرّف العميل المراد إعادة توزيع سنداته.</param>
    public static async Task ReallocateAsync(SqliteTransaction transaction, string customerId)
    {
        // نجلب سندات القبض التي ما زال فيها رصيد متاح للتوزيع؛ وإذا لم توجد نخرج فورًا.
        List<(string Id, long Amount)> openBonds = await ReadIdAmountPairsAsync(transaction, SelectBondsWithUnallocatedAmountSql, customerId);
        if (openBonds.Count == 0)
        {
            return;
        }

        // نجلب الفواتير المفتوحة للعميل؛ وإذا لم توجد تبقى السندات كرصيد دائن للعميل.
        List<(string Id, long Amount)> openInvoices = await ReadIdAmountPairsAsync(transaction, SelectOpenInvoicesForAllocationSql, customerId);
        if (openInvoices.Count == 0)
        {
            return;
        }

        // نوزّع مبالغ السندات المتاحة على الفواتير المفتوحة بالترتيب من الأقدم للأحدث.
        int invoiceIndex = 0;
        long currentInvoiceRemaining = openInvoices[0].Amount;

        foreach ((string bondId, long bondAvailable) in openBonds)
        {
            long remainingBond = bondAvailable;
            while (remainingBond > 0 && invoiceIndex < openInvoices.Count)
            {
                long allocated = Math.Min(remainingBond, currentInvoiceRemaining);
                await UpsertAllocationAsync(transaction, bondId, openInvoices[invoiceIndex].Id, allocated);

                remainingBond -= allocated;
                currentInvoiceRemaining -= allocated;

                if (currentInvoiceRemaining == 0)
                {
                    invoiceIndex++;
                    if (invoiceIndex < openInvoices.Count)
                    {
                        currentInvoiceRemaining = openInvoices[invoiceIndex].Amount;
                    }
                }
            }
        }
    }

    /// <summary>
    /// يقرأ قائمة أزواج (المعرّف، المبلغ المتبقي) من استعلام محدد داخل المعاملة الحالية.
    /// </summary>
    private static async Task<List<(string Id, long Amount)>> ReadIdAmountPairsAsync(SqliteTransaction transaction, string sql, string customerId)
    {
        var items = new List<(string Id, long Amount)>();
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("@customerId", customerId);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add((reader.GetString(0), reader.GetInt64(1)));
        }

        return items;
    }

    /// <summary>
    /// يزيد مبلغ توزيع نشط قائم بين نفس السند والفاتورة، أو ينشئ توزيعًا جديدًا إن لم يوجد.
    /// </summary>
    private static async Task UpsertAllocationAsync(SqliteTransaction transaction, string bondId, string invoiceId, long amount)
    {
        await using var updateCommand = transaction.Connection!.CreateCommand();
        updateCommand.Transaction = transaction;
        updateCommand.CommandText = IncrementExistingAllocationSql;
        updateCommand.Parameters.AddWithValue("@amount", amount);
        updateCommand.Parameters.AddWithValue("@bondId", bondId);
        updateCommand.Parameters.AddWithValue("@invoiceId", invoiceId);

        int updated = await updateCommand.ExecuteNonQueryAsync();
        if (updated > 0)
        {
            return;
        }

        await using var insertCommand = transaction.Connection!.CreateCommand();
        insertCommand.Transaction = transaction;
        insertCommand.CommandText = InsertAllocationSql;
        insertCommand.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
        insertCommand.Parameters.AddWithValue("@bondId", bondId);
        insertCommand.Parameters.AddWithValue("@invoiceId", invoiceId);
        insertCommand.Parameters.AddWithValue("@amount", amount);

        await insertCommand.ExecuteNonQueryAsync();
    }
}
