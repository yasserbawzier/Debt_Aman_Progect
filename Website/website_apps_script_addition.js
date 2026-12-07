// ============================================================================
// سكربت الموقع الرسمي المستقل لشيت Website (SiteSettings + Reviews)
// الصق هذا الكود بالكامل في ملف Apps Script الخاص بشيت Website ثم اعمل Deploy
// عند تعديل السكربت لاحقًا، حدّث النشر الحالي إلى إصدار جديد حتى يعمل doGet المحدث.
// ============================================================================

const SITE_SETTINGS_SHEET_NAME = "SiteSettings";
const REVIEWS_SHEET_NAME = "Reviews";

// يجب أن يوفر سكربت الاشتراكات GET action=getStoreCount ويعيد العدد الإجمالي فقط.
const SUBSCRIPTIONS_WEB_APP_URL = "https://script.google.com/macros/s/AKfycbwPUA6QDjDynnMJtdZ2m_G5fezP3jydQ6dsBMqtDt-IMfdLIzXm6yynKkeipIYJOGIjHw/exec";

// استقبال طلبات GET من الموقع لجلب الإعدادات والأسعار وعدد المستخدمين والآراء المعتمدة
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

// جلب بيانات الموقع من أوراق SiteSettings و Reviews
function handleGetSiteData() {
  const settingsSheet = getOrCreateSiteSettingsSheet();
  const reviewsSheet = getOrCreateReviewsSheet();

  // قراءة إعدادات الموقع (العمود A: المفتاح، العمود B: القيمة)
  const settingsRows = settingsSheet.getDataRange().getValues();
  const settings = {};
  for (let i = 1; i < settingsRows.length; i++) {
    const key = String(settingsRows[i][0] || "").trim();
    const value = String(settingsRows[i][1] || "").trim();
    if (key) {
      settings[key] = value;
    }
  }

  // نقرأ العدد الحقيقي من سكربت الاشتراكات؛ إذا تعذّر الجلب سيرسل null للموقع.
  let usersCount = null;
  try {
    usersCount = fetchSubscriptionsCount();
  } catch (err) {
    console.error("تعذّر جلب عدد المتاجر من شيت الاشتراكات:", err);
  }

  // قراءة الآراء المعتمدة فقط (العمود F: Approved يساوي TRUE أو نعم أو 1)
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

  // عرض أحدث الآراء أولاً (حتى 9 آراء)
  reviews.reverse();

  return jsonResponse({
    ok: true,
    usersCount: usersCount,
    settings: settings,
    reviews: reviews.slice(0, 9)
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
    sheet.appendRow(["apkDownloadUrl", "https://drive.google.com/file/d/17CKkR7-istvScR6H4i5HZ-iCefwqkZsd/view?usp=drive_link", "رابط التحميل المباشر لملف APK (من GitHub Releases أو Google Drive)"]);
    sheet.appendRow(["whatsappPhone", "967736664065", "رقم واتساب الدعم والاشتراكات بالصيغة الدولية"]);
    sheet.appendRow(["usersCount", "50", "عدد المستخدمين الظاهر في الموقع (يُستخدم إذا لم يُربط بشيت Subscriptions)"]);
    sheet.appendRow(["baseUsersOffset", "0", "رقم اختياري يُضاف فوق عدد Subscriptions عند الربط"]);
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
    sheet.appendRow([formatDateTime(new Date()), "أبو محمد الصالح", "بقالة الأمان", 5, "تطبيق ممتاز جدًا وريّحني من الدفتر الورقي، والأجمل أنه يشتغل بدون إنترنت.", true]);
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
