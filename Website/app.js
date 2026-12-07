// ============================================================================
// أمان الديون — منطق الموقع الرسمي والربط الحي مع Google Sheets
// ============================================================================

const SITE_CONFIG = {
    // رابط سكربت Google Apps Script الخاص بملف الشيت الجديد (Website)
    appsScriptUrl: "https://script.google.com/macros/s/AKfycbzRnqoTjEZiiDt5NmU0pDHNV9cehvCE1Vs2Ck8C7o_cbLK431v4qJsNZqmp98aBb_dB/exec",
    subscriptionsCountUrl: "https://script.google.com/macros/s/AKfycbwPUA6QDjDynnMJtdZ2m_G5fezP3jydQ6dsBMqtDt-IMfdLIzXm6yynKkeipIYJOGIjHw/exec",

    // القيم الافتراضية الذكية (تُستبدل تلقائيًا بالقيم الحيّة من ورقة SiteSettings في Google Sheets)
    defaults: {
        appVersion: "v1.0",
        apkDownloadUrl: "https://drive.google.com/uc?export=download&id=17CKkR7-istvScR6H4i5HZ-iCefwqkZsd",
        whatsappPhone: "967736664065",
        usersCount: null,
        prices: {
            yer: { symbol: "ر.ي", monthly: "2,500", yearly: "25,000" },
            sar: { symbol: "ر.س", monthly: "15", yearly: "150" },
            usd: { symbol: "$", monthly: "4", yearly: "40" }
        },
        reviews: [
            {
                name: "أبو محمد الصالح",
                store: "بقالة الأمان",
                rating: 5,
                comment: "تطبيق ممتاز جدًا وريّحني من الدفتر الورقي، والأجمل أنه يشتغل بدون إنترنت وكشف الحساب PDF يطلع مرتب."
            },
            {
                name: "عبدالله الحداد",
                store: "محل مواد غذائية",
                rating: 5,
                comment: "سهل جدًا في الاستخدام حتى للي ما يفهم كثير في الجوالات، وإرسال رسالة الفاتورة عبر واتساب ميزة رائعة."
            },
            {
                name: "سالم باوزير",
                store: "محل قطع غيار",
                rating: 5,
                comment: "أهم شيء بالنسبة لي النسخ الاحتياطي التلقائي عشان ما تضيع حسابات العملاء، جربته شهر واشتركت سنوي فورًا."
            }
        ]
    }
};

// الحالة الحالية للموقع
const state = {
    currency: "yer",
    rating: 5,
    data: structuredClone(SITE_CONFIG.defaults)
};

// ============================================================================
// 1. تهيئة الصفحة عند التحميل
// ============================================================================
document.addEventListener("DOMContentLoaded", () => {
    const yearEl = document.getElementById("currentYear");
    if (yearEl) {
        yearEl.textContent = String(new Date().getFullYear());
    }

    setupMobileMenu();
    setupCurrencySwitcher();
    setupReviewModal();

    // نعرض القيم الافتراضية فورًا ليكون الموقع سريعًا، ثم نحدّثه بالبيانات الحيّة من Google Sheets
    renderAll();
    fetchLiveSheetData();
});

// ============================================================================
// 2. جلب البيانات الحيّة من Google Sheets (SiteSettings + Subscriptions + Reviews)
// ============================================================================
async function fetchLiveSheetData() {
    if (SITE_CONFIG.appsScriptUrl) {
        try {
            const url = `${SITE_CONFIG.appsScriptUrl}?action=getSiteData`;
            const response = await fetch(url, { method: "GET" });
            if (!response.ok) {
                throw new Error(`تعذّر جلب إعدادات الموقع (HTTP ${response.status}).`);
            }

            const payload = await response.json();
            if (!payload || !payload.ok) {
                throw new Error(payload && payload.error ? payload.error : "استجابة إعدادات الموقع غير صالحة.");
            }

            // تحديث إعدادات الموقع من ورقة SiteSettings
            if (payload.settings) {
                const s = payload.settings;
                if (s.appVersion) state.data.appVersion = s.appVersion;
                if (typeof s.apkDownloadUrl === "string") {
                    const sheetDownloadUrl = normalizeApkDownloadUrl(s.apkDownloadUrl);
                    if (sheetDownloadUrl) state.data.apkDownloadUrl = sheetDownloadUrl;
                }
                if (s.whatsappPhone) state.data.whatsappPhone = s.whatsappPhone;

                if (s.monthlyYER) state.data.prices.yer.monthly = s.monthlyYER;
                if (s.yearlyYER) state.data.prices.yer.yearly = s.yearlyYER;
                if (s.monthlySAR) state.data.prices.sar.monthly = s.monthlySAR;
                if (s.yearlySAR) state.data.prices.sar.yearly = s.yearlySAR;
                if (s.monthlyUSD) state.data.prices.usd.monthly = s.monthlyUSD;
                if (s.yearlyUSD) state.data.prices.usd.yearly = s.yearlyUSD;
            }

            if (Number.isSafeInteger(payload.usersCount) && payload.usersCount >= 0) {
                state.data.usersCount = payload.usersCount;
            }

            if (Array.isArray(payload.reviews) && payload.reviews.length > 0) {
                state.data.reviews = payload.reviews;
            }
        } catch (err) {
            console.error("تعذّر جلب إعدادات الموقع من Google Sheets:", err);
        }
    }

    if (!Number.isSafeInteger(state.data.usersCount) || state.data.usersCount < 0) {
        try {
            state.data.usersCount = await fetchSubscriptionsCount();
        } catch (err) {
            console.error("تعذّر جلب عدد المتاجر من شيت الاشتراكات:", err);
        }
    }

    renderAll();
}

async function fetchSubscriptionsCount() {
    const url = `${SITE_CONFIG.subscriptionsCountUrl}?action=getStoreCount`;
    const response = await fetch(url, { method: "GET" });
    if (!response.ok) {
        throw new Error(`تعذّر جلب عدد المتاجر (HTTP ${response.status}).`);
    }

    const payload = await response.json();
    if (!payload || !payload.ok || !Number.isSafeInteger(payload.usersCount) || payload.usersCount < 0) {
        throw new Error("استجابة عدد المتاجر غير صالحة.");
    }
    return payload.usersCount;
}

function normalizeApkDownloadUrl(value) {
    const rawUrl = value.trim();
    if (!rawUrl) return "";

    let url;
    try {
        url = new URL(rawUrl);
    } catch {
        return "";
    }

    if (url.protocol !== "https:" && url.protocol !== "http:") return "";

    if (url.hostname === "drive.google.com") {
        const fileMatch = url.pathname.match(/^\/file\/d\/([^/]+)/);
        if (fileMatch) {
            return `https://drive.google.com/uc?export=download&id=${encodeURIComponent(fileMatch[1])}`;
        }
    }

    return url.href;
}

// ============================================================================
// 3. تحديث عناصر الواجهة (الروابط، الأسعار، الإحصائيات، الآراء)
// ============================================================================
function renderAll() {
    renderLinksAndMeta();
    renderPrices();
    renderReviews();
}

function renderLinksAndMeta() {
    const { appVersion, apkDownloadUrl, whatsappPhone, usersCount } = state.data;

    const versionEl = document.getElementById("appVersionText");
    if (versionEl) versionEl.textContent = appVersion;

    const usersEl = document.getElementById("liveUsersCount");
    if (usersEl) {
        usersEl.textContent = Number.isSafeInteger(usersCount) && usersCount >= 0
            ? `+${usersCount.toLocaleString("en-US")}`
            : "...";
    }

    document.querySelectorAll(".js-apk-link").forEach((el) => {
        if (apkDownloadUrl) {
            el.setAttribute("href", apkDownloadUrl);
            el.setAttribute("target", "_blank");
            el.setAttribute("rel", "noopener");
            el.removeAttribute("aria-disabled");
        } else {
            el.removeAttribute("href");
            el.setAttribute("aria-disabled", "true");
        }
    });

    const generalMsg = encodeURIComponent("السلام عليكم، أريد الاستفسار عن تطبيق أمان الديون.");
    const waUrl = `https://wa.me/${whatsappPhone}?text=${generalMsg}`;
    document.querySelectorAll(".js-whatsapp-link").forEach((el) => {
        el.setAttribute("href", waUrl);
    });
}

function renderPrices() {
    const currencyInfo = state.data.prices[state.currency] || state.data.prices.yer;
    const monthlyEl = document.getElementById("monthlyPriceValue");
    const yearlyEl = document.getElementById("yearlyPriceValue");

    const formatPrice = (val, symbol) =>
        symbol === "$" ? `$${val}` : `${val} ${symbol}`;

    const monthlyText = formatPrice(currencyInfo.monthly, currencyInfo.symbol);
    const yearlyText = formatPrice(currencyInfo.yearly, currencyInfo.symbol);

    if (monthlyEl) monthlyEl.textContent = monthlyText;
    if (yearlyEl) yearlyEl.textContent = yearlyText;

    // تحديث روابط الاشتراك عبر واتساب بالباقة والعملة المختارة
    const phone = state.data.whatsappPhone;
    const monthlyMsg = encodeURIComponent(`السلام عليكم، أرغب بالاشتراك في الباقة الشهرية لتطبيق أمان الديون (${monthlyText}).`);
    const yearlyMsg = encodeURIComponent(`السلام عليكم، أرغب بالاشتراك في الباقة السنوية لتطبيق أمان الديون (${yearlyText}).`);

    document.querySelectorAll(".js-subscribe-monthly").forEach((el) => {
        el.setAttribute("href", `https://wa.me/${phone}?text=${monthlyMsg}`);
    });
    document.querySelectorAll(".js-subscribe-yearly").forEach((el) => {
        el.setAttribute("href", `https://wa.me/${phone}?text=${yearlyMsg}`);
    });
}

function renderReviews() {
    const container = document.getElementById("reviewsContainer");
    if (!container) return;

    container.innerHTML = "";
    state.data.reviews.forEach((item) => {
        const card = document.createElement("article");
        card.className = "review-card";

        const starsCount = Math.max(1, Math.min(5, Number(item.rating) || 5));
        const stars = "★".repeat(starsCount) + "☆".repeat(5 - starsCount);
        const initial = (item.name || "ت").trim().charAt(0);

        card.innerHTML = `
            <div class="review-stars" aria-label="تقييم ${starsCount} من 5">${stars}</div>
            <p class="review-text"></p>
            <div class="review-author">
                <div class="review-avatar"></div>
                <div>
                    <strong></strong>
                    <span></span>
                </div>
            </div>
        `;

        // نستخدم textContent لمنع أي حقن HTML (XSS) من النصوص القادمة من الشيت
        card.querySelector(".review-text").textContent = `«${item.comment || ""}»`;
        card.querySelector(".review-avatar").textContent = initial;
        card.querySelector(".review-author strong").textContent = item.name || "تاجر";
        card.querySelector(".review-author span").textContent = item.store || "مستخدم أمان الديون";

        container.appendChild(card);
    });
}

// ============================================================================
// 4. محوّل العملة والقائمة المنسدلة للجوال
// ============================================================================
function setupCurrencySwitcher() {
    const buttons = document.querySelectorAll(".currency-btn");
    buttons.forEach((btn) => {
        btn.addEventListener("click", () => {
            buttons.forEach((b) => {
                b.classList.remove("active");
                b.setAttribute("aria-selected", "false");
            });
            btn.classList.add("active");
            btn.setAttribute("aria-selected", "true");
            state.currency = btn.dataset.currency || "yer";
            renderPrices();
        });
    });
}

function setupMobileMenu() {
    const toggle = document.getElementById("menuToggle");
    const menu = document.getElementById("mobileMenu");
    if (!toggle || !menu) return;

    toggle.addEventListener("click", () => {
        const isOpen = menu.classList.toggle("open");
        toggle.setAttribute("aria-expanded", String(isOpen));
    });

    menu.querySelectorAll("a").forEach((link) => {
        link.addEventListener("click", () => {
            menu.classList.remove("open");
            toggle.setAttribute("aria-expanded", "false");
        });
    });
}

// ============================================================================
// 5. نافذة إرسال رأي جديد إلى ورقة Reviews في Google Sheets
// ============================================================================
function setupReviewModal() {
    const modal = document.getElementById("reviewModal");
    const openBtn = document.getElementById("openReviewModalBtn");
    const closeBtn = document.getElementById("closeReviewModalBtn");
    const form = document.getElementById("reviewForm");
    const feedback = document.getElementById("reviewFeedback");
    const submitBtn = document.getElementById("submitReviewBtn");
    const starButtons = document.querySelectorAll(".star-btn");

    if (!modal || !openBtn || !closeBtn || !form) return;

    const closeModal = () => {
        modal.hidden = true;
    };

    openBtn.addEventListener("click", () => {
        feedback.hidden = true;
        modal.hidden = false;
    });

    closeBtn.addEventListener("click", closeModal);
    modal.addEventListener("click", (e) => {
        if (e.target === modal) closeModal();
    });

    starButtons.forEach((btn) => {
        btn.addEventListener("click", () => {
            state.rating = Number(btn.dataset.rating) || 5;
            starButtons.forEach((b) => {
                b.classList.toggle("active", Number(b.dataset.rating) <= state.rating);
            });
        });
    });

    form.addEventListener("submit", async (e) => {
        e.preventDefault();

        const name = document.getElementById("reviewerName").value.trim();
        const store = document.getElementById("reviewerStore").value.trim();
        const comment = document.getElementById("reviewerComment").value.trim();

        if (!name || !comment) {
            showFeedback(feedback, "يرجى كتابة اسمك ورأيك أولاً.", false);
            return;
        }

        submitBtn.disabled = true;
        submitBtn.textContent = "جاري إرسال رأيك...";

        try {
            const response = await fetch(SITE_CONFIG.appsScriptUrl, {
                method: "POST",
                headers: { "Content-Type": "text/plain;charset=utf-8" },
                body: JSON.stringify({
                    action: "submitReview",
                    name,
                    store,
                    rating: state.rating,
                    comment
                })
            });

            const result = await response.json();
            if (result && result.ok) {
                form.reset();
                state.rating = 5;
                starButtons.forEach((b) => b.classList.add("active"));
                showFeedback(feedback, "شكرًا لك! تم استلام رأيك بنجاح وسيظهر في الموقع فور مراجعته.", true);
            } else {
                showFeedback(feedback, "تعذّر إرسال الرأي حاليًا، يرجى المحاولة لاحقًا.", false);
            }
        } catch (err) {
            showFeedback(feedback, "تأكد من اتصالك بالإنترنت وحاول مجددًا.", false);
        } finally {
            submitBtn.disabled = false;
            submitBtn.textContent = "إرسال الرأي";
        }
    });
}

function showFeedback(el, message, isSuccess) {
    el.textContent = message;
    el.className = `form-feedback ${isSuccess ? "success" : "error"}`;
    el.hidden = false;
}
