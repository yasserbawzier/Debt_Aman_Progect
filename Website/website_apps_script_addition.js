// ============================================================================
// سكربت الموقع الرسمي المستقل لشيت Website (SiteSettings + Reviews + FAQ)
// الصق هذا الكود بالكامل في ملف Apps Script الخاص بشيت Website ثم اعمل Deploy (New version)
// ============================================================================

const SITE_SETTINGS_SHEET_NAME = "SiteSettings";
const REVIEWS_SHEET_NAME = "Reviews";
const FAQ_SHEET_NAME = "FAQ";

// يجب أن يوفر سكربت الاشتراكات GET action=getStoreCount ويعيد العدد الإجمالي فقط.
const SUBSCRIPTIONS_WEB_APP_URL = "https://script.google.com/macros/s/AKfycbwPUA6QDjDynnMJtdZ2m_G5fezP3jydQ6dsBMqtDt-IMfdLIzXm6yynKkeipIYJOGIjHw/exec";

// استقبال طلبات GET من الموقع لجلب الإعدادات والأسعار وعدد المستخدمين والآراء والأسئلة الشائعة
function doGet(e) {
  try {
    const action = (e && e.parameter && e.parameter.action) ? String(e.parameter.action) : "getSiteData";
    if (action === "getSiteData") {
      return handleGetSiteData();
    }
    return jsonResponse({ ok: false, error: "unknown_get_action" });
  } catch (err) {
    return jsonResponse({ ok: false, error: err.toString() });
  }
}

// استقبال طلبات POST من الموقع (إرسال رأي جديد من الزوار)
function doPost(e) {
  const lock = LockService.getScriptLock();
  try {
    lock.waitLock(10000);
    const body = JSON.parse((e && e.postData && e.postData.contents) ? e.postData.contents : "{}");

    if (body.action === "submitReview") {
      return handleSubmitReview(body);
    }

    return jsonResponse({ ok: false, error: "unknown_action" });
  } catch (err) {
    return jsonResponse({ ok: false, error: err.toString() });
  } finally {
    lock.releaseLock();
  }
}

// جلب بيانات الموقع من أوراق SiteSettings و Reviews و FAQ
function handleGetSiteData() {
  const settingsSheet = getOrCreateSiteSettingsSheet();
  const reviewsSheet = getOrCreateReviewsSheet();
  const faqSheet = getOrCreateFaqSheet();

  // 1. قراءة إعدادات الموقع (العمود A: المفتاح، العمود B: القيمة)
  const settingsRows = settingsSheet.getDataRange().getValues();
  const settings = {};
  for (let i = 1; i < settingsRows.length; i++) {
    const key = String(settingsRows[i][0] || "").trim();
    const value = String(settingsRows[i][1] || "").trim();
    if (key) {
      settings[key] = value;
    }
  }

  // 2. قراءة العدد الحقيقي من سكربت الاشتراكات؛ إذا تعذّر الجلب سيرسل null للموقع.
  let usersCount = null;
  try {
    usersCount = fetchSubscriptionsCount();
  } catch (err) {
    console.error("تعذّر جلب عدد المتاجر من شيت الاشتراكات:", err);
  }

  // 3. قراءة الآراء المعتمدة فقط (العمود F: Approved يساوي TRUE أو نعم أو 1)
  const reviewRows = reviewsSheet.getDataRange().getValues();
  const reviews = [];
  for (let i = 1; i < reviewRows.length; i++) {
    const approvedRaw = String(reviewRows[i][5] || "").trim().toLowerCase();
    const isApproved = approvedRaw === "true" || approvedRaw === "نعم" || approvedRaw === "yes" || approvedRaw === "1";
    if (!isApproved) continue;

    reviews.push({
      date: String(reviewRows[i][0] || "").trim(),
      name: String(reviewRows[i][1] || "").trim(),
      store: String(reviewRows[i][2] || "").trim(),
      rating: Number(reviewRows[i][3]) || 5,
      comment: String(reviewRows[i][4] || "").trim()
    });
  }
  reviews.reverse();

  // 4. قراءة الأسئلة الشائعة المفعّلة (العمود A: السؤال، B: الإجابة، C: الترتيب، D: Active)
  const faqRows = faqSheet.getDataRange().getValues();
  const faqs = [];
  for (let i = 1; i < faqRows.length; i++) {
    const question = String(faqRows[i][0] || "").trim();
    const answer = String(faqRows[i][1] || "").trim();
    const orderVal = Number(faqRows[i][2]);
    const activeRaw = String(faqRows[i][3] || "true").trim().toLowerCase();
    const isActive = activeRaw === "true" || activeRaw === "نعم" || activeRaw === "yes" || activeRaw === "1";

    if (!question || !answer || !isActive) continue;

    faqs.push({
      question: question,
      answer: answer,
      order: Number.isFinite(orderVal) ? orderVal : i
    });
  }
  faqs.sort((a, b) => a.order - b.order);

  return jsonResponse({
    ok: true,
    usersCount: usersCount,
    settings: settings,
    reviews: reviews.slice(0, 16),
    faqs: faqs
  });
}

function fetchSubscriptionsCount() {
  const response = UrlFetchApp.fetch(`${SUBSCRIPTIONS_WEB_APP_URL}?action=getStoreCount`, {
    muteHttpExceptions: true
  });
  if (response.getResponseCode() !== 200) {
    throw new Error(`Subscriptions endpoint returned HTTP ${response.getResponseCode()}.`);
  }

  const payload = JSON.parse(response.getContentText());
  const count = Number(payload && payload.usersCount);
  if (!payload || !payload.ok || !Number.isSafeInteger(count) || count < 0) {
    throw new Error("Subscriptions endpoint returned an invalid count.");
  }
  return count;
}

// استقبال رأي جديد من نموذج الموقع وحفظه في ورقة Reviews بحالة FALSE بانتظار موافقتك
function handleSubmitReview(body) {
  const name = String(body.name || "").trim().slice(0, 60);
  const store = String(body.store || "").trim().slice(0, 80);
  const rating = Math.max(1, Math.min(5, parseInt(body.rating, 10) || 5));
  const comment = String(body.comment || "").trim().slice(0, 300);

  if (!name || !comment) {
    return jsonResponse({ ok: false, error: "missing_review_fields" });
  }

  const sheet = getOrCreateReviewsSheet();
  const nowStr = formatDateTime(new Date());

  // يُحفظ بـ FALSE في عمود Approved؛ غيّرها إلى TRUE أو «نعم» ليظهر فورًا في الموقع
  sheet.appendRow([nowStr, name, store, rating, comment, false]);

  return jsonResponse({ ok: true });
}

// إنشاء ورقة SiteSettings تلقائيًا بإعدادات افتراضية جاهزة للتعديل
function getOrCreateSiteSettingsSheet() {
  const ss = SpreadsheetApp.getActiveSpreadsheet();
  let sheet = ss.getSheetByName(SITE_SETTINGS_SHEET_NAME);
  if (!sheet) {
    sheet = ss.insertSheet(SITE_SETTINGS_SHEET_NAME);
    sheet.appendRow(["Key", "Value", "الوصف (للتوضيح فقط)"]);
    sheet.appendRow(["appVersion", "v1.0", "إصدار التطبيق الظاهر في الموقع"]);
    sheet.appendRow(["apkDownloadUrl", "https://github.com/yasserbawzier/debt-aman-releases/releases/latest/download/debtaman.apk", "رابط التحميل المباشر لملف APK من GitHub Releases"]);
    sheet.appendRow(["whatsappPhone", "967736664065", "رقم واتساب الدعم والاشتراكات بالصيغة الدولية"]);
    sheet.appendRow(["monthlyYER", "2,500", "سعر الباقة الشهرية بالريال اليمني"]);
    sheet.appendRow(["yearlyYER", "25,000", "سعر الباقة السنوية بالريال اليمني"]);
    sheet.appendRow(["monthlySAR", "15", "سعر الباقة الشهرية بالريال السعودي"]);
    sheet.appendRow(["yearlySAR", "150", "سعر الباقة السنوية بالريال السعودي"]);
    sheet.appendRow(["monthlyUSD", "4", "سعر الباقة الشهرية بالدولار الأمريكي"]);
    sheet.appendRow(["yearlyUSD", "40", "سعر الباقة السنوية بالدولار الأمريكي"]);
    sheet.setFrozenRows(1);
  }
  return sheet;
}

// إنشاء ورقة Reviews تلقائيًا
function getOrCreateReviewsSheet() {
  const ss = SpreadsheetApp.getActiveSpreadsheet();
  let sheet = ss.getSheetByName(REVIEWS_SHEET_NAME);
  if (!sheet) {
    sheet = ss.insertSheet(REVIEWS_SHEET_NAME);
    sheet.appendRow(["Date", "Name", "Store", "Rating", "Comment", "Approved"]);
    sheet.appendRow([formatDateTime(new Date()), "أبو محمد الصالح", "بقالة الأمان", 5, "تطبيق ممتاز جدًا وريّحني من الدفتر الورقي، والأجمل أنه يشتغل بدون إنترنت وكشف الحساب PDF يطلع مرتب.", true]);
    sheet.setFrozenRows(1);
  }
  return sheet;
}

// إنشاء ورقة FAQ تلقائيًا لإدارة الأسئلة الشائعة من Google Sheets مباشرة
function getOrCreateFaqSheet() {
  const ss = SpreadsheetApp.getActiveSpreadsheet();
  let sheet = ss.getSheetByName(FAQ_SHEET_NAME);
  if (!sheet) {
    sheet = ss.insertSheet(FAQ_SHEET_NAME);
    sheet.appendRow(["Question", "Answer", "Order", "Active"]);
    sheet.appendRow(["هل يعمل التطبيق بدون اتصال بالإنترنت؟", "نعم، يعمل التطبيق أوفلاين بنسبة 95% في كافة عملياتك اليومية (إضافة العملاء، الفواتير، سندات القبض، وكشوفات الحساب PDF). تحتاج الإنترنت فقط عند تسجيل حسابك لأول مرة وعند المزامنة والنسخ الاحتياطي السحابي.", 1, true]);
    sheet.appendRow(["كيف أثبّت التطبيق على جوالي الأندرويد؟", "اضغط على زر «تحميل مباشر للأندرويد» لينزل ملف debtaman.apk مباشرة في تنزيلات المتصفح، ثم افتحه واسمح بالتثبيت من هذا المصدر، وخلال ثوانٍ يكون التطبيق جاهزًا للعمل.", 2, true]);
    sheet.appendRow(["كيف تعمل الفترة التجريبية المجانية والباقات؟", "تحصل فور التسجيل على 30 يومًا مجانًا بكامل الميزات دون قيود وبدون بطاقة بنكية. بعدها يمكنك اختيار الاشتراك الشهري أو السنوي بالعملة التي تناسبك (ريال يمني، ريال سعودي، أو دولار).", 3, true]);
    sheet.appendRow(["ماذا يحدث لبياناتي إذا غيّرت جوالي أو ضاع؟", "بفضل النسخ الاحتياطي السحابي التلقائي والمحلي، تبقى كافة بيانات عملائك وفواتيرك محفوظة بأمان ويمكنك استعادتها بسهولة على جهازك الجديد.", 4, true]);
    sheet.setFrozenRows(1);
  }
  return sheet;
}

function formatDateTime(date) {
  return Utilities.formatDate(date, Session.getScriptTimeZone(), "yyyy-MM-dd HH:mm");
}

function jsonResponse(obj) {
  return ContentService
    .createTextOutput(JSON.stringify(obj))
    .setMimeType(ContentService.MimeType.JSON);
}
