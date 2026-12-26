-- ============================================================================
-- قاعدة البيانات المحلية لتطبيق أمان الديون (SQLite - .NET MAUI)
-- الإصدار الرشيق المعتمد وفق قواعد المشروع
-- ============================================================================
-- ملاحظات تشغيلية ومعمارية:
-- 1. هذا المخطط مصمم ليعمل بدون إنترنت تماماً (Offline-First) بأقصى سرعة ممكنة.
-- 2. كافة المعرفات الأساسية (id) تستخدم نصوص GUID فريدة (36 حرفاً) لسجلات قاعدة البيانات.
-- 3. العملة المعتمدة موحدة: الريال اليمني (YER).
-- 4. الحذف منطقي فقط (Soft Delete) عبر IsDeleted للحفاظ على الرصيد والتدقيق المالي.
-- ============================================================================

PRAGMA foreign_keys = ON;

-- 1. جدول بيانات المحل والجهاز وقفل الأمان
-- ملاحظة: قاعدة البيانات مخصصة لمتجر واحد؛ تُحفظ بياناته هنا ولا يتكرر StoreId في الجداول الأخرى.
CREATE TABLE IF NOT EXISTS "Stores" (
  "id" TEXT PRIMARY KEY,                       -- المعرف الفريد للمحل (GUID)
  "StoreName" TEXT NOT NULL,                   -- اسم المحل / البقالة الظاهر في الفواتير
  "StorePhone" TEXT NOT NULL UNIQUE,           -- رقم هاتف التاجر للتعريف بحسابه
  "PasswordHash" TEXT NOT NULL,                -- الرمز السري المشفر (SHA256) لقفل وفتح التطبيق في وضع الأوفلاين
  "IsActive" BOOLEAN NOT NULL DEFAULT 1        -- حالة تفعيل الحساب
);

-- 2. جدول الاشتراكات والترخيص المحلي (Subscriptions)
-- ملاحظة: هذه القاعدة تخص متجراً واحداً، لذلك لا يحتاج جدول الاشتراكات إلى StoreId.
CREATE TABLE IF NOT EXISTS "Subscriptions" (
  "id" TEXT PRIMARY KEY,                       -- المعرف الفريد للاشتراك (GUID)
  "PlanType" TEXT NOT NULL,                    -- نوع الخطة (Trial تجريبي, Monthly شهري, Yearly سنوي, Lifetime)
  "StartDate" TEXT NOT NULL,                   -- تاريخ بداية الاشتراك بصيغة ISO8601
  "EndDate" TEXT NOT NULL,                     -- تاريخ انتهاء الاشتراك بصيغة ISO8601
  "IsActive" BOOLEAN NOT NULL DEFAULT 1,       -- 1 = الاشتراك المعتمد الحالي
  "LastCheckDate" TEXT NOT NULL                -- آخر تاريخ تم فيه فتح التطبيق لمنع إرجاع ساعة الجوال للخلف
);

-- 3. جدول العملاء
-- ملاحظة: الرصيد لا يُخزّن كعمود، بل يُحسب دائماً داخل قاعدة البيانات (SUM) من الفواتير وسندات القبض النشطة.
CREATE TABLE IF NOT EXISTS "Customers" (
  "id" TEXT PRIMARY KEY,                       -- المعرف الفريد للعميل (GUID)
  "Name" TEXT NOT NULL,                        -- اسم العميل
  "Phone" TEXT,                                -- رقم هاتف العميل (للتواصل وإرسال الكشوفات عبر الواتساب)
  "CreditLimit" INTEGER DEFAULT 0,             -- الحد الائتماني المسموح به للدين (0 = غير محدد)
  "AccountType" INTEGER NOT NULL DEFAULT 0,    -- 0 = عميل، 1 = مورد
  "IsDeleted" BOOLEAN NOT NULL DEFAULT 0,      -- 1 = عميل ملغي/محذوف منطقياً
  "CreatedAt" TEXT NOT NULL DEFAULT '',
  "UpdatedAt" TEXT NOT NULL DEFAULT ''
);

-- 4. جدول الفواتير والديون
-- ملاحظة: مبالغ السداد تُستخرج من جدول توزيع سندات القبض ولا تُكرر داخل الفاتورة.
CREATE TABLE IF NOT EXISTS "Invoices" (
  "id" TEXT PRIMARY KEY,                       -- المعرف الفريد للفاتورة (GUID)
  "InvoiceNumber" INTEGER NOT NULL,            -- رقم الفاتورة التسلسلي الظاهر للتاجر والعميل (يبدأ من 100)
  "CustomerId" TEXT NOT NULL,                  -- معرف العميل المدين
  "Total" INTEGER NOT NULL,                    -- إجمالي الفاتورة بالريال اليمني
  "Notes" TEXT,                                -- بيان الفاتورة وملاحظة التسجيل السريع
  "IsDetailed" BOOLEAN NOT NULL DEFAULT 0,     -- 0 = تسجيل سريع بمبلغ وملاحظة فقط، 1 = تحتوي أصنافاً تفصيلية
  "IsDeleted" BOOLEAN NOT NULL DEFAULT 0,      -- 1 = فاتورة ملغية منطقياً
  "IssueDate" TEXT NOT NULL,                   -- تاريخ إصدار الفاتورة الفعلي بصيغة ISO8601 (yyyy-MM-ddTHH:mm:ss)
  FOREIGN KEY ("CustomerId") REFERENCES "Customers"("id") ON DELETE RESTRICT ON UPDATE CASCADE
);

-- 5. جدول أصناف الفاتورة التفصيلية
-- ملاحظة: يُستخدم فقط عندما تكون الفاتورة تفصيلية (IsDetailed = 1).
CREATE TABLE IF NOT EXISTS "InvoiceItems" (
  "id" TEXT PRIMARY KEY,                       -- المعرف الفريد للصنف (GUID)
  "InvoiceId" TEXT NOT NULL,                   -- معرف الفاتورة التابع لها
  "ItemName" TEXT NOT NULL,                    -- اسم الصنف أو السلعة
  "Quantity" REAL NOT NULL DEFAULT 1.0,        -- الكمية بنوع REAL لدعم أوزان الخضار والكسور (مثل 1.5 كجم)
  "UnitPrice" INTEGER NOT NULL,                -- سعر الحبة / الكيلو بالريال اليمني
  "IsDeleted" BOOLEAN NOT NULL DEFAULT 0,      -- 1 = صنف ملغي منطقياً (حذف ناعم)
  FOREIGN KEY ("InvoiceId") REFERENCES "Invoices"("id") ON DELETE RESTRICT ON UPDATE CASCADE
);

-- 6. جدول سندات القبض والسداد
-- ملاحظة: تفاصيل توزيع مبلغ السند على الفواتير تُحفظ في جدول PaymentAllocations.
CREATE TABLE IF NOT EXISTS "PaymentBonds" (
  "id" TEXT PRIMARY KEY,                       -- المعرف الفريد للسند (GUID)
  "BondNumber" INTEGER NOT NULL,               -- رقم السند التسلسلي الظاهر للتاجر والعميل (يبدأ من 100)
  "CustomerId" TEXT NOT NULL,                  -- معرف العميل المسدد
  "Amount" INTEGER NOT NULL,                   -- المبلغ المدفوع نقداً بالريال اليمني
  "Notes" TEXT,                                -- ملاحظة وبيان السند
  "IsDeleted" BOOLEAN NOT NULL DEFAULT 0,      -- 1 = سند ملغي منطقياً
  "IssueDate" TEXT NOT NULL,                   -- تاريخ إصدار السند الفعلي بصيغة ISO8601 (yyyy-MM-ddTHH:mm:ss)
  FOREIGN KEY ("CustomerId") REFERENCES "Customers"("id") ON DELETE RESTRICT ON UPDATE CASCADE
);

-- 7. جدول توزيع سندات القبض على الفواتير
-- ملاحظة: السند الواحد يمكن توزيعه على عدة فواتير، ويمكن للفاتورة استقبال عدة سندات.
CREATE TABLE IF NOT EXISTS "PaymentAllocations" (
  "id" TEXT PRIMARY KEY,                       -- المعرف الفريد لعملية التوزيع (GUID)
  "PaymentBondId" TEXT NOT NULL,               -- سند القبض الذي خُصص منه المبلغ
  "InvoiceId" TEXT NOT NULL,                   -- الفاتورة التي خُصص لها المبلغ
  "AllocatedAmount" INTEGER NOT NULL CHECK ("AllocatedAmount" > 0), -- المبلغ المخصص لهذه الفاتورة
  "IsDeleted" BOOLEAN NOT NULL DEFAULT 0,      -- 1 = توزيع ملغي منطقياً (حذف ناعم)
  FOREIGN KEY ("PaymentBondId") REFERENCES "PaymentBonds"("id") ON DELETE RESTRICT ON UPDATE CASCADE,
  FOREIGN KEY ("InvoiceId") REFERENCES "Invoices"("id") ON DELETE RESTRICT ON UPDATE CASCADE
);

-- ============================================================================
-- فهارس مساعدة للاستعلامات المتكررة على الجداول التي قد تكبر بياناتها
-- ============================================================================
-- تسريع البحث اللحظي في أسماء العملاء النشطين أثناء الكتابة
CREATE INDEX IF NOT EXISTS "idx_customers_name"
  ON "Customers"("Name")
  WHERE "IsDeleted" = 0;

-- تسريع البحث في أرقام هواتف العملاء النشطين
CREATE INDEX IF NOT EXISTS "idx_customers_phone"
  ON "Customers"("Phone")
  WHERE "IsDeleted" = 0;

-- تسريع ترتيب العملاء النشطين حسب تاريخ آخر تحديث (للقائمة مع Paging)
CREATE INDEX IF NOT EXISTS "idx_customers_updated"
  ON "Customers"("UpdatedAt" DESC)
  WHERE "IsDeleted" = 0;

-- تسريع جلب فواتير العميل النشطة (الأحدث أولاً) وحساب مجموع فواتيره بـ SUM
CREATE INDEX IF NOT EXISTS "idx_invoices_customer_date"
  ON "Invoices"("CustomerId", "IssueDate" DESC)
  WHERE "IsDeleted" = 0;

-- تسريع جلب أحدث الفواتير العامة مرتبة بالتاريخ في شاشة الحركات
CREATE INDEX IF NOT EXISTS "idx_invoices_issue_date"
  ON "Invoices"("IssueDate" DESC)
  WHERE "IsDeleted" = 0;

-- تسريع جلب أصناف الفاتورة التفصيلية النشطة
CREATE INDEX IF NOT EXISTS "idx_invoice_items_invoice"
  ON "InvoiceItems"("InvoiceId")
  WHERE "IsDeleted" = 0;

-- تسريع الإكمال التلقائي لأسماء المنتجات أثناء كتابة الفاتورة التفصيلية
CREATE INDEX IF NOT EXISTS "idx_invoice_items_name"
  ON "InvoiceItems"("ItemName")
  WHERE "IsDeleted" = 0;

-- تسريع جلب سندات قبض العميل النشطة (الأحدث أولاً) وحساب مجموع سداداته بـ SUM
CREATE INDEX IF NOT EXISTS "idx_payment_bonds_customer_date"
  ON "PaymentBonds"("CustomerId", "IssueDate" DESC)
  WHERE "IsDeleted" = 0;

-- تسريع جلب أحدث السندات العامة مرتبة بالتاريخ في شاشة الحركات
CREATE INDEX IF NOT EXISTS "idx_payment_bonds_issue_date"
  ON "PaymentBonds"("IssueDate" DESC)
  WHERE "IsDeleted" = 0;

-- منع تكرار توزيع نفس السند على نفس الفاتورة للسجلات النشطة، وتسريع البحث برقم السند
CREATE UNIQUE INDEX IF NOT EXISTS "ux_payment_allocations_bond_invoice_active"
  ON "PaymentAllocations"("PaymentBondId", "InvoiceId")
  WHERE "IsDeleted" = 0;

-- تسريع جمع المبالغ المخصصة لكل فاتورة نشطة
CREATE INDEX IF NOT EXISTS "idx_payment_allocations_invoice"
  ON "PaymentAllocations"("InvoiceId")
  WHERE "IsDeleted" = 0;
