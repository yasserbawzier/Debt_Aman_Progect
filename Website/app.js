// ============================================================================
// أمان الديون — منطق الموقع الرسمي والربط الحي مع Google Sheets (Settings + Reviews + FAQ)
// ============================================================================

const SITE_CONFIG = {
    // رابط سكربت Google Apps Script الخاص بملف الشيت (Website)
    appsScriptUrl: "https://script.google.com/macros/s/AKfycbzRnqoTjEZiiDt5NmU0pDHNV9cehvCE1Vs2Ck8C7o_cbLK431v4qJsNZqmp98aBb_dB/exec",
    subscriptionsCountUrl: "https://script.google.com/macros/s/AKfycbwPUA6QDjDynnMJtdZ2m_G5fezP3jydQ6dsBMqtDt-IMfdLIzXm6yynKkeipIYJOGIjHw/exec",

    // القيم الافتراضية الذكية (تُستبدل تلقائيًا بالقيم الحيّة من Google Sheets فور استجابته)
    defaults: {
        appVersion: "v1.0",
        apkDownloadUrl: "https://github.com/yasserbawzier/debt-aman-releases/releases/latest/download/debtaman.apk",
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
            },
            {
                name: "خالد العتيبي",
                store: "متجر النخبة للإلكترونيات",
                rating: 5,
                comment: "كنت أضيع ساعات كل نهاية شهر في جرد الدفتر الورقي، الآن أرسل كشف الحساب PDF لعملائي في ثوانٍ."
            },
            {
                name: "فهد القحطاني",
                store: "مؤسسة النور التجارية",
                rating: 5,
                comment: "يعمل بدون إنترنت داخل المستودع بسرعة عالية، وسندات القبض تتوزع تلقائيًا على الفواتير المفتوحة."
            }
        ],
        faqs: [
            {
                question: "هل يعمل التطبيق بدون اتصال بالإنترنت؟",
                answer: "نعم، يعمل التطبيق أوفلاين بنسبة 95% في كافة عملياتك اليومية (إضافة العملاء، الفواتير، سندات القبض، وكشوفات الحساب PDF). تحتاج الإنترنت فقط عند تسجيل حسابك لأول مرة وعند المزامنة والنسخ الاحتياطي السحابي."
            },
            {
                question: "كيف أثبّت التطبيق على جوالي الأندرويد؟",
                answer: "اضغط على زر «تحميل مباشر للأندرويد» لينزل ملف debtaman.apk مباشرة في تنزيلات المتصفح، ثم افتحه واسمح بالتثبيت من هذا المصدر، وخلال ثوانٍ يكون التطبيق جاهزًا للعمل."
            },
            {
                question: "كيف تعمل الفترة التجريبية المجانية والباقات؟",
                answer: "تحصل فور التسجيل على 30 يومًا مجانًا بكامل الميزات دون قيود وبدون بطاقة بنكية. بعدها يمكنك اختيار الاشتراك الشهري أو السنوي بالعملة التي تناسبك (ريال يمني، ريال سعودي، أو دولار)."
            },
            {
                question: "ماذا يحدث لبياناتي إذا غيّرت جوالي أو ضاع؟",
                answer: "بفضل النسخ الاحتياطي السحابي التلقائي والمحلي، تبقى كافة بيانات عملائك وفواتيرك محفوظة بأمان ويمكنك استعادتها بسهولة على جهازك الجديد."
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

// حالة عدّاد عدد المتاجر النشطة المتحرك أثناء الجلب من Google Sheets
const usersCounter = {
    currentValue: 0,
    loadingTimerId: null,
    settleRafId: null,
    isLoading: false,
    hasResolved: false
};

// حالة شريط الآراء الدائري
const reviewsCarousel = {
    index: 0,
    timerId: null,
    isPaused: false,
    isAnimating: false,
    baseCount: 0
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
    setupReviewsCarouselControls();
    setupDownloadFeedback();

    // نعرض القيم الافتراضية فورًا ليكون الموقع سريعًا، ونشغّل العدّاد المتحرك حتى يصل الرقم الحقيقي من Google Sheets
    startUsersCountLoadingAnimation();
    renderAll();
    fetchLiveSheetData();
});

// ============================================================================
// 2. جلب البيانات الحيّة من Google Sheets (SiteSettings + Subscriptions + Reviews + FAQ)
// ============================================================================
async function fetchLiveSheetData() {
    // نطلب بيانات الموقع وعدد المتاجر بالتوازي لتقليل وقت الانتظار للنصف
    const siteDataPromise = SITE_CONFIG.appsScriptUrl
        ? fetchSiteDataPayload()
        : Promise.resolve(null);
    const subscriptionsCountPromise = SITE_CONFIG.subscriptionsCountUrl
        ? fetchSubscriptionsCount().catch((err) => {
            console.error("تعذّر جلب عدد المتاجر من شيت الاشتراكات:", err);
            return null;
        })
        : Promise.resolve(null);

    const [payload, fallbackUsersCount] = await Promise.all([siteDataPromise, subscriptionsCountPromise]);

    if (payload) {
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

        if (Array.isArray(payload.faqs) && payload.faqs.length > 0) {
            state.data.faqs = payload.faqs;
        }
    }

    if ((!Number.isSafeInteger(state.data.usersCount) || state.data.usersCount < 0) &&
        Number.isSafeInteger(fallbackUsersCount) && fallbackUsersCount >= 0) {
        state.data.usersCount = fallbackUsersCount;
    }

    // ننهي عدّاد الانتظار ونثبّت الرقم الحقيقي بحركة سلسة
    resolveUsersCountAnimation(state.data.usersCount);
    renderAll();
}

async function fetchSiteDataPayload() {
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

        return payload;
    } catch (err) {
        console.error("تعذّر جلب إعدادات الموقع من Google Sheets:", err);
        return null;
    }
}

// يبدأ عدّادًا رقميًا متصاعدًا سلسًا في خانة «عدد المتاجر النشطة» حتى تصل النتيجة من Google Sheets
function startUsersCountLoadingAnimation() {
    stopUsersCountTimers();
    usersCounter.isLoading = true;
    usersCounter.hasResolved = false;
    usersCounter.currentValue = 0;
    setUsersCountElementsText("+0");

    // نزيد العدّاد تصاعديًا بشكل مستمر بدون رجوع للصفر حتى تصل النتيجة من Google Sheets
    usersCounter.loadingTimerId = setInterval(() => {
        if (!usersCounter.isLoading) return;
        const step = usersCounter.currentValue < 100 ? 7 : (usersCounter.currentValue < 400 ? 19 : 37);
        usersCounter.currentValue += step;
        setUsersCountElementsText(`+${usersCounter.currentValue.toLocaleString("en-US")}`);
    }, 55);
}

// يوقف عدّاد الانتظار ويحرك الرقم بنعومة ليستقر على العدد الحقيقي القادم من Google Sheets
function resolveUsersCountAnimation(finalCount) {
    stopUsersCountTimers();
    usersCounter.isLoading = false;
    usersCounter.hasResolved = true;

    if (!Number.isSafeInteger(finalCount) || finalCount < 0) {
        setUsersCountElementsText("—");
        return;
    }

    const startValue = usersCounter.currentValue;
    const durationMs = 650;
    const startTime = performance.now();

    const animateStep = (now) => {
        const elapsed = now - startTime;
        const progress = Math.min(1, elapsed / durationMs);
        // منحنى تباطؤ ناعم (easeOutCubic) للاستقرار بدقة على العدد الحقيقي
        const eased = 1 - Math.pow(1 - progress, 3);
        const value = Math.round(startValue + (finalCount - startValue) * eased);

        usersCounter.currentValue = value;
        setUsersCountElementsText(`+${value.toLocaleString("en-US")}`);

        if (progress < 1) {
            usersCounter.settleRafId = requestAnimationFrame(animateStep);
        } else {
            usersCounter.settleRafId = null;
        }
    };

    usersCounter.settleRafId = requestAnimationFrame(animateStep);
}

function stopUsersCountTimers() {
    if (usersCounter.loadingTimerId) {
        clearInterval(usersCounter.loadingTimerId);
        usersCounter.loadingTimerId = null;
    }
    if (usersCounter.settleRafId) {
        cancelAnimationFrame(usersCounter.settleRafId);
        usersCounter.settleRafId = null;
    }
}

function setUsersCountElementsText(text) {
    document.querySelectorAll(".js-live-users-count").forEach((el) => {
        el.textContent = text;
    });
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
// 3. تحديث عناصر الواجهة (الروابط، رمز QR الحقيقي، الأسعار، الآراء، الأسئلة الشائعة)
// ============================================================================
function renderAll() {
    renderLinksAndMeta();
    renderPrices();
    renderReviewsCarousel();
    renderFaqs();
}

function renderLinksAndMeta() {
    const { appVersion, apkDownloadUrl, whatsappPhone, usersCount } = state.data;

    document.querySelectorAll(".js-app-version").forEach((el) => {
        el.textContent = appVersion;
    });

    // لا نكتب فوق العدّاد أثناء حركته التمهيدية أو حركة الاستقرار النهائية
    if (!usersCounter.isLoading && !usersCounter.settleRafId && usersCounter.hasResolved) {
        const usersDisplay = Number.isSafeInteger(usersCount) && usersCount >= 0
            ? `+${usersCount.toLocaleString("en-US")}`
            : "—";
        setUsersCountElementsText(usersDisplay);
    }

    // روابط التحميل المباشر لملف APK (تنزيل في نفس الصفحة داخل تنزيلات المتصفح بدون فتح تبويب فارغ)
    const isDirectApkDownload = /\.apk(?:$|[?#])/i.test(apkDownloadUrl);
    document.querySelectorAll(".js-apk-link").forEach((el) => {
        if (apkDownloadUrl) {
            el.setAttribute("href", apkDownloadUrl);
            if (isDirectApkDownload) {
                el.setAttribute("download", "debtaman.apk");
                el.removeAttribute("target");
                el.removeAttribute("rel");
            } else {
                el.removeAttribute("download");
                el.setAttribute("target", "_blank");
                el.setAttribute("rel", "noopener");
            }
            el.removeAttribute("aria-disabled");
        } else {
            el.removeAttribute("href");
            el.removeAttribute("download");
            el.removeAttribute("target");
            el.removeAttribute("rel");
            el.setAttribute("aria-disabled", "true");
        }
    });

    // توليد رمز QR حقيقي تلقائيًا من رابط التحميل القادم من Google Sheets
    const qrImg = document.getElementById("apkQrImage");
    if (qrImg && apkDownloadUrl) {
        const qrApiUrl = `https://api.qrserver.com/v1/create-qr-code/?size=220x220&margin=6&color=001D37&bgcolor=FFFFFF&data=${encodeURIComponent(apkDownloadUrl)}`;
        if (qrImg.getAttribute("src") !== qrApiUrl) {
            qrImg.setAttribute("src", qrApiUrl);
        }
    }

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

    document.querySelectorAll(".currency-label").forEach((el) => {
        el.textContent = currencyInfo.symbol;
    });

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

// ============================================================================
// 4. شريط الآراء الدائري (4 شرائح ظاهرة تتحرك الواحدة خلف الأخرى بشكل دائري مستمر)
// ============================================================================
function renderReviewsCarousel() {
    const track = document.getElementById("reviewsTrack");
    if (!track) return;

    stopReviewsAutoSlide();
    track.innerHTML = "";

    let items = Array.isArray(state.data.reviews) && state.data.reviews.length > 0
        ? state.data.reviews.slice()
        : SITE_CONFIG.defaults.reviews.slice();

    // نضمن وجود 4 شرائح على الأقل حتى يكون العرض الدائري ممتلئًا وسلسًا دائمًا
    while (items.length < 4) {
        items = items.concat(items);
    }

    reviewsCarousel.baseCount = items.length;
    reviewsCarousel.index = 0;

    // نضيف أول 4 بطاقات مرة ثانية في نهاية المسار لتحقيق التفاف دائري سلس بدون أي قفزة
    const extendedItems = items.concat(items.slice(0, 4));
    extendedItems.forEach((item) => {
        track.appendChild(createReviewSlideCard(item));
    });

    track.classList.add("no-transition");
    track.style.transform = "translateX(0px)";
    void track.offsetWidth;
    track.classList.remove("no-transition");

    startReviewsAutoSlide();
}

// تنظيف وتنسيق النصوص القادمة من Google Sheets (إزالة المسافات الزائدة مع الحفاظ على فواصل الأسطر)
function normalizeSheetText(value) {
    return String(value || "")
        .replace(/\r\n?/g, "\n")
        .split("\n")
        .map((line) => line.replace(/[ \t]+/g, " ").trim())
        .join("\n")
        .replace(/\n{3,}/g, "\n\n")
        .trim();
}

function createReviewSlideCard(item) {
    const card = document.createElement("article");
    card.className = "review-slide-card";

    const starsCount = Math.max(1, Math.min(5, Number(item.rating) || 5));
    const stars = "★".repeat(starsCount) + "☆".repeat(5 - starsCount);
    const cleanName = normalizeSheetText(item.name) || "تاجر";
    const cleanStore = normalizeSheetText(item.store) || "مستخدم أمان الديون";
    const cleanComment = normalizeSheetText(item.comment);
    const initial = cleanName.charAt(0) || "ت";
    const isLongComment = cleanComment.length > 155 || cleanComment.split("\n").length > 4;

    card.innerHTML = `
        <div class="flex flex-col gap-3 min-w-0">
            <div class="text-amber-500 text-base tracking-wider" aria-label="تقييم ${starsCount} من 5"></div>
            <p class="review-text text-sm text-light-on-surface"></p>
            <button type="button" class="review-more-btn hidden self-start text-xs font-bold text-brand-teal hover:underline">اقرأ المزيد</button>
        </div>
        <div class="flex items-center gap-3 pt-3 border-t border-light-surface-container min-w-0">
            <div class="review-avatar w-10 h-10 rounded-full bg-light-primary text-white font-extrabold text-sm flex items-center justify-center shrink-0"></div>
            <div class="min-w-0 flex-1">
                <strong class="review-name block text-sm font-extrabold text-light-primary truncate"></strong>
                <span class="review-store block text-xs text-light-on-surface-variant truncate"></span>
            </div>
        </div>
    `;

    const textEl = card.querySelector(".review-text");
    const moreBtn = card.querySelector(".review-more-btn");

    card.querySelector("[aria-label]").textContent = stars;
    textEl.textContent = cleanComment ? `«${cleanComment}»` : "";
    card.querySelector(".review-avatar").textContent = initial;
    card.querySelector(".review-name").textContent = cleanName;
    card.querySelector(".review-store").textContent = cleanStore;

    if (isLongComment) {
        textEl.classList.add("is-clamped");
        moreBtn.classList.remove("hidden");
        moreBtn.addEventListener("click", () => {
            const expanded = !textEl.classList.contains("is-clamped");
            textEl.classList.toggle("is-clamped", expanded);
            moreBtn.textContent = expanded ? "اقرأ المزيد" : "عرض أقل";
        });
    }

    return card;
}

function setupReviewsCarouselControls() {
    const viewport = document.getElementById("reviewsCarouselViewport");
    const prevBtn = document.getElementById("reviewsPrevBtn");
    const nextBtn = document.getElementById("reviewsNextBtn");

    if (viewport) {
        viewport.addEventListener("mouseenter", () => { reviewsCarousel.isPaused = true; });
        viewport.addEventListener("mouseleave", () => { reviewsCarousel.isPaused = false; });
        viewport.addEventListener("touchstart", () => { reviewsCarousel.isPaused = true; }, { passive: true });
        viewport.addEventListener("touchend", () => { reviewsCarousel.isPaused = false; }, { passive: true });
    }

    if (nextBtn) {
        nextBtn.addEventListener("click", () => slideReviewsBy(1));
    }
    if (prevBtn) {
        prevBtn.addEventListener("click", () => slideReviewsBy(-1));
    }

    window.addEventListener("resize", () => applyReviewsTrackPosition(false));
}

function getReviewCardStepPx() {
    const track = document.getElementById("reviewsTrack");
    if (!track || !track.firstElementChild) return 0;
    const cardWidth = track.firstElementChild.getBoundingClientRect().width;
    const gap = parseFloat(getComputedStyle(track).gap) || 16;
    return cardWidth + gap;
}

function applyReviewsTrackPosition(animated) {
    const track = document.getElementById("reviewsTrack");
    if (!track) return;

    const stepPx = getReviewCardStepPx();
    if (!animated) {
        track.classList.add("no-transition");
    }
    track.style.transform = `translateX(-${reviewsCarousel.index * stepPx}px)`;
    if (!animated) {
        void track.offsetWidth;
        track.classList.remove("no-transition");
    }
}

function slideReviewsBy(delta) {
    const track = document.getElementById("reviewsTrack");
    if (!track || reviewsCarousel.baseCount === 0 || reviewsCarousel.isAnimating) return;

    reviewsCarousel.isAnimating = true;

    if (delta > 0) {
        reviewsCarousel.index += 1;
        applyReviewsTrackPosition(true);

        if (reviewsCarousel.index >= reviewsCarousel.baseCount) {
            setTimeout(() => {
                reviewsCarousel.index = 0;
                applyReviewsTrackPosition(false);
                reviewsCarousel.isAnimating = false;
            }, 680);
            return;
        }
    } else {
        if (reviewsCarousel.index <= 0) {
            reviewsCarousel.index = reviewsCarousel.baseCount;
            applyReviewsTrackPosition(false);
        }
        reviewsCarousel.index -= 1;
        applyReviewsTrackPosition(true);
    }

    setTimeout(() => {
        reviewsCarousel.isAnimating = false;
    }, 680);
}

function startReviewsAutoSlide() {
    stopReviewsAutoSlide();
    reviewsCarousel.timerId = setInterval(() => {
        if (!reviewsCarousel.isPaused && !document.hidden) {
            slideReviewsBy(1);
        }
    }, 3400);
}

function stopReviewsAutoSlide() {
    if (reviewsCarousel.timerId) {
        clearInterval(reviewsCarousel.timerId);
        reviewsCarousel.timerId = null;
    }
}

// ============================================================================
// 6. عرض الأسئلة الشائعة الديناميكية من Google Sheets (ورقة FAQ)
// ============================================================================
function renderFaqs() {
    const container = document.getElementById("faqContainer");
    if (!container) return;

    container.innerHTML = "";
    const faqs = Array.isArray(state.data.faqs) && state.data.faqs.length > 0
        ? state.data.faqs
        : SITE_CONFIG.defaults.faqs;

    faqs.forEach((item, index) => {
        const wrapper = document.createElement("div");
        wrapper.className = "faq-item rounded-2xl bg-white border border-light-outline-variant";
        wrapper.setAttribute("data-open", index === 0 ? "true" : "false");

        wrapper.innerHTML = `
            <button type="button" class="faq-trigger w-full p-5 flex items-center justify-between gap-4 text-right">
                <span class="faq-question text-sm md:text-base font-extrabold text-light-primary"></span>
                <span class="material-symbols-outlined faq-chevron text-light-primary shrink-0" aria-hidden="true">expand_more</span>
            </button>
            <div class="faq-content">
                <div class="faq-inner">
                    <div class="faq-answer-wrap">
                        <p class="faq-answer text-sm text-light-on-surface-variant"></p>
                    </div>
                </div>
            </div>
        `;

        wrapper.querySelector(".faq-question").textContent = normalizeSheetText(item.question);
        wrapper.querySelector(".faq-answer").textContent = normalizeSheetText(item.answer);

        wrapper.querySelector(".faq-trigger").addEventListener("click", () => {
            const isOpen = wrapper.getAttribute("data-open") === "true";
            wrapper.setAttribute("data-open", isOpen ? "false" : "true");
        });

        container.appendChild(wrapper);
    });
}

// ============================================================================
// 7. محوّل العملة والقائمة المنسدلة وإشعار بدء التنزيل
// ============================================================================
function setupCurrencySwitcher() {
    const buttons = document.querySelectorAll(".currency-btn");
    buttons.forEach((btn) => {
        btn.addEventListener("click", () => {
            buttons.forEach((b) => {
                b.classList.remove("bg-light-primary", "text-white");
                b.classList.add("text-light-on-surface");
                b.setAttribute("aria-selected", "false");
            });
            btn.classList.add("bg-light-primary", "text-white");
            btn.classList.remove("text-light-on-surface");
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

function setupDownloadFeedback() {
    const mainBtn = document.getElementById("mainApkDownloadBtn");
    const feedback = document.getElementById("downloadFeedback");
    if (!mainBtn || !feedback) return;

    mainBtn.addEventListener("click", () => {
        feedback.classList.remove("hidden");
    });
}

// ============================================================================
// 8. نافذة إرسال رأي جديد إلى ورقة Reviews في Google Sheets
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
