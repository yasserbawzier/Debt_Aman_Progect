// ============================================================================
// أمان الديون — محرك التطبيق التجريبي التفاعلي الكامل داخل إطار الجوال بالموقع
// يطابق شاشات ونوافذ التطبيق الحقيقية (التسجيل، العملاء، الحركات، كشف الحساب، الإعدادات، PDF)
// ============================================================================

(function () {
    const CURRENCY = "ر.ي";

    const INITIAL_STATE = () => ({
        storeName: "متجر الأمان للتجارة",
        storePhone: "736664065",
        storeCode: "#ST-1001",
        page: "clients", // register | clients | transactions | statement | settings
        clientFilter: "all", // all | topDebt | credit | overdue
        clientSearch: "",
        txSearch: "",
        statementCustomerId: 1,
        statementUnpaidOnly: false,
        nextCustomerId: 5,
        nextInvoiceNum: 219,
        nextReceiptNum: 105,
        customers: [
            { id: 1, name: "محمد علي الحداد", phone: "771234567", overdueDays: 12 },
            { id: 2, name: "عبدالله الصالح", phone: "711555210", overdueDays: 42 },
            { id: 3, name: "سالم باوزير", phone: "733987654", overdueDays: 0 },
            { id: 4, name: "بقالة النور", phone: "777441200", overdueDays: 35 }
        ],
        transactions: [
            { id: "inv-218", type: "invoice", number: 218, customerId: 1, amount: 45000, date: "2026/12/05", notes: "مواد غذائية — فاتورة شهرية", isDetailed: false, items: [] },
            { id: "rc-104", type: "receipt", number: 104, customerId: 1, amount: 20000, date: "2026/12/07", notes: "دفعة نقدية من الحساب" },
            { id: "inv-217", type: "invoice", number: 217, customerId: 2, amount: 120000, date: "2026/10/25", notes: "بضاعة جملة", isDetailed: true, items: [{ name: "كرتون زيت", qty: 4, price: 30000 }] },
            { id: "rc-103", type: "receipt", number: 103, customerId: 3, amount: 15000, date: "2026/12/01", notes: "دفعة مقدمة لحساب العميل" },
            { id: "inv-216", type: "invoice", number: 216, customerId: 4, amount: 65000, date: "2026/11/02", notes: "مستلزمات متجر", isDetailed: false, items: [] }
        ],
        modal: null, // { type: 'invoice'|'receipt'|'customerForm'|'customerDetails'|'txDetails'|'statementPdf'|'allDebtsPdf'|'changePass', ... }
        toast: null
    });

    const PAGE_TO_STEP = {
        register: 0,
        clients: 1,
        transactions: 2,
        statement: 3,
        settings: 4
    };
    const STEP_TO_PAGE = ["register", "clients", "transactions", "statement", "settings"];

    const STEP_LABELS = [
        "1 / 5 — التسجيل والدخول",
        "2 / 5 — شاشة العملاء",
        "3 / 5 — شاشة الحركات",
        "4 / 5 — كشف حساب العميل",
        "5 / 5 — الإعدادات وكشف الكل"
    ];

    const SCREEN_HINTS = {
        register: {
            mobile: "جرّب تعديل اسم المتجر ثم اضغط «دخول إلى المتجر الآن».",
            right: [
                { icon: "store", color: "bg-light-primary text-white", title: "تسجيل سريع لمتجرك", text: "أدخل اسم متجرك ورقم الهاتف وكلمة المرور لتبدأ العمل خلال ثوانٍ." },
                { icon: "verified_user", color: "bg-light-success-container text-light-on-success-container", title: "تجربة 30 يوماً مجاناً", text: "تُفعّل تلقائياً فور إنشاء الحساب بدون أي بطاقة بنكية." }
            ],
            left: [
                { icon: "edit", color: "bg-light-secondary-container text-light-on-secondary-container", title: "جرّب التعديل الآن!", text: "غيّر اسم المتجر داخل الشاشة واضغط «دخول» لتراه يظهر في كل التطبيق." },
                { icon: "wifi_off", color: "bg-light-surface-container text-light-primary", title: "يعمل أوفلاين بعدها", text: "بعد التسجيل الأول يعمل التطبيق محلياً بالكامل بدون إنترنت." }
            ]
        },
        clients: {
            mobile: "جرّب الضغط على «فاتورة» أو «سند قبض» أو زر (+) أو اسم أي عميل.",
            right: [
                { icon: "receipt_long", color: "bg-light-error-container text-light-on-error-container", title: "إنشاء فاتورة فورية", text: "اضغط «فاتورة» لتفتح نافذة الفاتورة السريعة أو التفصيلية بالأصناف." },
                { icon: "payments", color: "bg-light-success-container text-light-on-success-container", title: "سند قبض وتوزيع آلي", text: "اضغط «سند قبض» وسجّل دفعة ليتحدث رصيد العميل فوراً." }
            ],
            left: [
                { icon: "person_add", color: "bg-light-primary text-white", title: "إضافة وتعديل وحذف عميل", text: "اضغط زر (+) لإضافة عميل جديد، أو اضغط على اسم أي عميل لتفاصيله وحذفه." },
                { icon: "filter_list", color: "bg-light-secondary-container text-light-on-secondary-container", title: "بحث وفلاتر ذكية", text: "جرّب فلاتر «الأعلى ديناً»، «له فلوس»، و«متأخرون +30» والبحث الفوري." }
            ]
        },
        transactions: {
            mobile: "اضغط على أي فاتورة أو سند لعرض تفاصيله أو حذفه وتحديث الرصيد.",
            right: [
                { icon: "summarize", color: "bg-light-credit-container text-light-on-credit-container", title: "ملخص داخل كل فاتورة", text: "تعرض كل فاتورة الإجمالي والمدفوع والمتبقي وحالة السداد بوضوح." },
                { icon: "search", color: "bg-light-secondary-container text-light-on-secondary-container", title: "بحث برقم الفاتورة أو العميل", text: "ابحث فوراً باسم العميل أو رقم الحركة مثل INV-218 أو RC-104." }
            ],
            left: [
                { icon: "delete_outline", color: "bg-light-error-container text-light-on-error-container", title: "تفاصيل وحذف تفاعلي", text: "اضغط على أي بطاقة حركة داخل الجوال لعرض تفاصيلها أو حذفها." },
                { icon: "sync", color: "bg-light-success-container text-light-on-success-container", title: "إعادة حساب آلية", text: "عند حذف أي حركة يُعاد حساب رصيد العميل وتوزيع السداد تلقائياً." }
            ]
        },
        statement: {
            mobile: "جرّب زر «غير المسددة» ثم اضغط «تصدير PDF» بالأسفل لمعاينة ورقة A4!",
            right: [
                { icon: "account_balance_wallet", color: "bg-light-error-container text-light-on-error-container", title: "بطاقة الرصيد الملونة", text: "تتلوّن تلقائياً حسب حالة العميل (أحمر: عليه دين، أزرق: له فلوس، أخضر: مسدّد)." },
                { icon: "filter_alt", color: "bg-light-secondary-container text-light-on-secondary-container", title: "فلتر التاريخ وغير المسددة", text: "اضغط زر «غير المسددة» لعرض الفواتير المفتوحة فقط." }
            ],
            left: [
                { icon: "picture_as_pdf", color: "bg-light-primary text-white", title: "تصدير PDF مقاس A4", text: "اضغط زر «تصدير PDF» أسفل الشاشة لتظهر لك ورقة الكشف الرسمية الحقيقية." },
                { icon: "share", color: "bg-light-success-container text-light-on-success-container", title: "جاهز للمشاركة بواتساب", text: "يحمل شعار واسم متجرك ورقم التواصل وجدول الحركات والرصيد النهائي." }
            ]
        },
        settings: {
            mobile: "اضغط «تقرير أرصدة جميع العملاء» لمشاهدة الكشف الشامل لجميع الديون PDF!",
            right: [
                { icon: "summarize", color: "bg-light-error-container text-light-on-error-container", title: "تقرير أرصدة جميع العملاء PDF", text: "اضغط عليه داخل الجوال ليعرض جميع المدينين ومن لهم فلوس مع الإجمالي العام!" },
                { icon: "cloud_done", color: "bg-light-success-container text-light-on-success-container", title: "مزامنة سحابية ونسخ محلي", text: "جرّب أزرار المزامنة والنسخ الاحتياطي لحفظ بيانات متجرك من الضياع." }
            ],
            left: [
                { icon: "workspace_premium", color: "bg-light-secondary-container text-light-on-secondary-container", title: "متابعة بيانات الاشتراك", text: "تعرض نوع الباقة وتاريخ البداية والانتهاء وعدد الأيام المتبقية بوضوح." },
                { icon: "lock_reset", color: "bg-light-surface-container text-light-primary", title: "أمان وحماية المتجر", text: "تغيير الرمز السري وتخصيص قوالب رسائل واتساب وSMS باسم متجرك." }
            ]
        }
    };

    let demo = INITIAL_STATE();
    let toastTimer = null;
    let isInteractingWithPhone = false;
    let draftInvoiceItems = [];
    let draftInvoiceDetailed = false;
    let isLoginMode = false;
    let activeTemplateTab = "receipt";

    function escapeHtml(str) {
        return String(str ?? "")
            .replace(/&/g, "&amp;")
            .replace(/</g, "&lt;")
            .replace(/>/g, "&gt;")
            .replace(/"/g, "&quot;");
    }

    function fmt(num) {
        return Math.abs(Math.round(Number(num) || 0)).toLocaleString("en-US");
    }

    function todayStr() {
        const d = new Date();
        const m = String(d.getMonth() + 1).padStart(2, "0");
        const day = String(d.getDate()).padStart(2, "0");
        return `${d.getFullYear()}/${m}/${day}`;
    }

    function getCustomerById(id) {
        return demo.customers.find((c) => c.id === id) || null;
    }

    // حساب رصيد العميل وتوزيع السداد على الفواتير (FIFO مثل PaymentAllocationReallocator)
    function computeCustomerLedger(customerId) {
        const txs = demo.transactions.filter((t) => t.customerId === customerId);
        let totalInvoices = 0;
        let totalReceipts = 0;
        txs.forEach((t) => {
            if (t.type === "invoice") totalInvoices += t.amount;
            else totalReceipts += t.amount;
        });

        let pool = totalReceipts;
        const invoicePaidMap = new Map();
        const invoicesOldestFirst = txs.filter((t) => t.type === "invoice").slice().reverse();
        invoicesOldestFirst.forEach((inv) => {
            const paid = Math.min(inv.amount, pool);
            pool -= paid;
            invoicePaidMap.set(inv.id, paid);
        });

        return {
            totalInvoices,
            totalReceipts,
            balance: totalInvoices - totalReceipts, // >0 عليه دين، <0 له فلوس، 0 مسدّد
            invoicePaidMap
        };
    }

    function getBalanceMeta(balance) {
        if (balance > 0) {
            return { border: "#BA1A1A", accent: "#8E1212", text: "#BA1A1A", badgeBg: "#FFDAD5", badgeText: "#930009", label: "عليه دين" };
        }
        if (balance < 0) {
            return { border: "#2151DA", accent: "#173BA3", text: "#2151DA", badgeBg: "#DCE1FF", badgeText: "#001551", label: "له فلوس" };
        }
        return { border: "#006C4C", accent: "#004E37", text: "#006C4C", badgeBg: "#89F8C7", badgeText: "#002114", label: "مسدّد" };
    }

    function showToast(msg) {
        demo.toast = msg;
        renderPhone();
        clearTimeout(toastTimer);
        toastTimer = setTimeout(() => {
            demo.toast = null;
            renderPhone();
        }, 2300);
    }

    function renderSideHints(page) {
        const cfg = SCREEN_HINTS[page] || SCREEN_HINTS.clients;
        const rightEl = document.getElementById("demoSideHintsRight");
        const leftEl = document.getElementById("demoSideHintsLeft");
        const mobileEl = document.getElementById("demoMobileHintText");

        const buildCard = (h) => `
            <div class="demo-side-hint flex items-start gap-3">
                <span class="w-10 h-10 rounded-xl ${h.color} flex items-center justify-center shrink-0">
                    <span class="material-symbols-outlined text-xl" aria-hidden="true">${h.icon}</span>
                </span>
                <div class="flex flex-col gap-0.5">
                    <div class="text-sm font-extrabold text-light-primary">${h.title}</div>
                    <p class="text-xs text-light-on-surface-variant leading-relaxed">${h.text}</p>
                </div>
            </div>
        `;

        if (rightEl) rightEl.innerHTML = cfg.right.map(buildCard).join("");
        if (leftEl) leftEl.innerHTML = cfg.left.map(buildCard).join("");
        if (mobileEl) mobileEl.textContent = cfg.mobile;
    }

    function syncStepIndicators(page) {
        const stepIdx = PAGE_TO_STEP[page] ?? 1;
        document.querySelectorAll("[data-step-btn]").forEach((btn, idx) => {
            const active = idx === stepIdx;
            btn.classList.toggle("bg-light-primary", active);
            btn.classList.toggle("text-white", active);
            btn.classList.toggle("bg-light-surface-container", !active);
            btn.classList.toggle("text-light-on-surface", !active);
            btn.setAttribute("aria-selected", String(active));
        });
        const label = document.getElementById("phoneStepLabel");
        const fill = document.getElementById("phoneProgressFill");
        if (label) label.textContent = STEP_LABELS[stepIdx] || "";
        if (fill) fill.style.width = `${((stepIdx + 1) / STEP_TO_PAGE.length) * 100}%`;
        renderSideHints(page);
    }

    function navigateToPage(page) {
        demo.page = page;
        demo.modal = null;
        if (page === "statement" && !getCustomerById(demo.statementCustomerId) && demo.customers.length > 0) {
            demo.statementCustomerId = demo.customers[0].id;
        }
        syncStepIndicators(page);
        renderPhone();
    }

    // ========================================================================
    // رسم الشاشات الحقيقية داخل الجوال
    // ========================================================================
    function renderBottomNav(activeTab) {
        const tabClass = (tab) => (tab === activeTab ? "text-[#016875] font-extrabold" : "text-[#43474D] font-semibold");
        return `
            <div class="bg-white border-t border-[#C3C6CE] py-1.5 px-2 grid grid-cols-3 text-center text-[9.5px] shrink-0">
                <button type="button" data-demo-nav="clients" class="${tabClass("clients")} flex flex-col items-center cursor-pointer hover:opacity-80">
                    <span class="material-symbols-outlined text-[18px]">group</span>
                    <span>العملاء</span>
                </button>
                <button type="button" data-demo-nav="transactions" class="${tabClass("transactions")} flex flex-col items-center cursor-pointer hover:opacity-80">
                    <span class="material-symbols-outlined text-[18px]">receipt_long</span>
                    <span>الحركات</span>
                </button>
                <button type="button" data-demo-nav="settings" class="${tabClass("settings")} flex flex-col items-center cursor-pointer hover:opacity-80">
                    <span class="material-symbols-outlined text-[18px]">settings</span>
                    <span>الإعدادات</span>
                </button>
            </div>
        `;
    }

    function renderRegisterPage() {
        if (isLoginMode) {
            return `
                <div class="flex-1 overflow-y-auto bg-[#FAF9FC] pt-8 pb-4 px-3.5 flex flex-col justify-center gap-3">
                    <div class="flex flex-col items-center text-center gap-1.5">
                        <div class="w-16 h-16 rounded-[18px] bg-[#143250] shadow-md overflow-hidden">
                            <img src="assets/app_logo.png" alt="" class="w-full h-full object-cover" />
                        </div>
                        <div class="text-lg font-extrabold text-[#001D37]">أمان الديون</div>
                        <div class="text-[10.5px] font-semibold text-[#43474D]">تسجيل الدخول إلى حساب متجر حالي</div>
                    </div>

                    <form id="demoRegisterForm" class="rounded-[20px] bg-white border border-[#C3C6CE] p-3.5 flex flex-col gap-2.5 shadow-sm">
                        <div class="p-2.5 rounded-[14px] bg-[#F3F7FA] border border-[#C3C6CE] flex items-center gap-2.5">
                            <span class="w-9 h-9 rounded-xl bg-[#89F8C7] text-[#002114] flex items-center justify-center shrink-0">
                                <span class="material-symbols-outlined text-lg">storefront</span>
                            </span>
                            <div class="leading-tight">
                                <div class="text-[9px] text-[#43474D]">المتجر المسجل</div>
                                <div class="text-xs font-extrabold text-[#001D37]">${escapeHtml(demo.storeName)}</div>
                            </div>
                        </div>
                        <input id="demoRegStoreName" type="hidden" value="${escapeHtml(demo.storeName)}" />
                        <input id="demoRegStorePhone" type="hidden" value="${escapeHtml(demo.storePhone)}" />
                        <div>
                            <label class="block text-[10px] font-bold text-[#001D37] mb-1">كلمة المرور</label>
                            <div class="flex items-center gap-2 rounded-xl bg-[#F3F4F6] border border-[#E2E5EC] px-2.5 py-1.5">
                                <span class="material-symbols-outlined text-sm text-[#43474D]">lock</span>
                                <input type="password" value="123456" class="w-full border-0 bg-transparent p-0 text-[11px] focus:ring-0" />
                                <span class="material-symbols-outlined text-sm text-[#73777E]">visibility</span>
                            </div>
                        </div>
                        <button type="submit" class="mt-1 w-full py-2.5 rounded-[14px] bg-[#001D37] text-white text-xs font-extrabold flex items-center justify-center gap-1.5 hover:opacity-95 cursor-pointer">
                            <span class="material-symbols-outlined text-sm">login</span>
                            <span>تسجيل الدخول</span>
                        </button>
                    </form>

                    <button type="button" data-demo-toggle-auth class="text-[10.5px] font-semibold text-[#43474D] text-center cursor-pointer">
                        متجر جديد؟ <span class="font-extrabold text-[#016875]">إنشاء حساب متجر جديد</span>
                    </button>
                </div>
            `;
        }

        return `
            <div class="flex-1 overflow-y-auto bg-[#FAF9FC] pt-8 pb-4 px-3.5 flex flex-col justify-center gap-3">
                <div class="flex flex-col items-center text-center gap-1.5">
                    <div class="w-16 h-16 rounded-[18px] bg-[#143250] shadow-md overflow-hidden">
                        <img src="assets/app_logo.png" alt="" class="w-full h-full object-cover" />
                    </div>
                    <div class="text-lg font-extrabold text-[#001D37]">أمان الديون</div>
                    <div class="text-[10.5px] font-semibold text-[#43474D]">سجّل دخولك لإدارة حسابات العملاء والفواتير</div>
                </div>

                <form id="demoRegisterForm" class="rounded-[20px] bg-white border border-[#C3C6CE] p-3.5 flex flex-col gap-2.5 shadow-sm">
                    <div>
                        <label class="block text-[10px] font-bold text-[#001D37] mb-1">اسم المتجر</label>
                        <div class="flex items-center gap-2 rounded-xl bg-[#F3F4F6] border border-[#E2E5EC] px-2.5 py-1.5">
                            <span class="material-symbols-outlined text-sm text-[#43474D]">storefront</span>
                            <input id="demoRegStoreName" type="text" value="${escapeHtml(demo.storeName)}" required placeholder="أدخل اسم المتجر" class="w-full border-0 bg-transparent p-0 text-[11px] font-bold focus:ring-0" />
                        </div>
                    </div>
                    <div>
                        <label class="block text-[10px] font-bold text-[#001D37] mb-1">رقم المتجر</label>
                        <div class="flex items-center gap-2 rounded-xl bg-[#F3F4F6] border border-[#E2E5EC] px-2.5 py-1.5">
                            <span class="material-symbols-outlined text-sm text-[#43474D]">call</span>
                            <input id="demoRegStorePhone" type="text" value="${escapeHtml(demo.storePhone)}" required dir="ltr" placeholder="771234567" class="w-full border-0 bg-transparent p-0 text-[11px] font-mono font-bold text-right focus:ring-0" />
                        </div>
                    </div>
                    <div>
                        <label class="block text-[10px] font-bold text-[#001D37] mb-1">كلمة المرور</label>
                        <div class="flex items-center gap-2 rounded-xl bg-[#F3F4F6] border border-[#E2E5EC] px-2.5 py-1.5">
                            <span class="material-symbols-outlined text-sm text-[#43474D]">lock</span>
                            <input type="password" value="123456" class="w-full border-0 bg-transparent p-0 text-[11px] focus:ring-0" />
                            <span class="material-symbols-outlined text-sm text-[#73777E]">visibility</span>
                        </div>
                    </div>
                    <button type="submit" class="mt-1 w-full py-2.5 rounded-[14px] bg-[#001D37] text-white text-xs font-extrabold flex items-center justify-center gap-1.5 hover:opacity-95 cursor-pointer">
                        <span class="material-symbols-outlined text-sm">login</span>
                        <span>تسجيل الدخول</span>
                    </button>
                </form>

                <button type="button" data-demo-toggle-auth class="text-[10.5px] font-semibold text-[#43474D] text-center cursor-pointer">
                    لديك حساب حالي؟ <span class="font-extrabold text-[#016875]">تسجيل الدخول بحساب موجود</span>
                </button>
            </div>
        `;
    }

    function renderClientsPage() {
        const enriched = demo.customers.map((c) => ({ ...c, ledger: computeCustomerLedger(c.id) }));
        let list = enriched.filter((c) => {
            const q = demo.clientSearch.trim().toLowerCase();
            if (q && !c.name.toLowerCase().includes(q) && !c.phone.includes(q)) return false;
            if (demo.clientFilter === "topDebt") return c.ledger.balance > 0;
            if (demo.clientFilter === "credit") return c.ledger.balance < 0;
            if (demo.clientFilter === "overdue") return c.ledger.balance > 0 && c.overdueDays >= 30;
            return true;
        });

        if (demo.clientFilter === "topDebt") {
            list.sort((a, b) => b.ledger.balance - a.ledger.balance);
        }

        const chip = (key, label) => {
            const active = demo.clientFilter === key;
            return `<button type="button" data-demo-filter="${key}" class="px-2 py-1 rounded-full text-[9px] font-bold shrink-0 cursor-pointer transition-colors ${active ? "bg-[#001D37] text-white" : "bg-white border border-[#C3C6CE] text-[#43474D]"}">${label}</button>`;
        };

        const cardsHtml = list.length === 0
            ? `<div class="py-10 text-center text-[11px] font-bold text-[#73777E]">لا يوجد عملاء مطابقون حاليًا</div>`
            : list.map((c) => {
                const m = getBalanceMeta(c.ledger.balance);
                return `
                    <div class="p-2.5 rounded-2xl bg-white border-2 flex flex-col gap-2 shadow-sm" style="border-color:${m.border}">
                        <div data-demo-customer-details="${c.id}" class="flex items-start justify-between gap-2 cursor-pointer">
                            <div>
                                <div class="text-[12px] font-extrabold text-[#1A1C1E]">${escapeHtml(c.name)}</div>
                                <div class="text-[9.5px] text-[#43474D] font-mono" dir="ltr">${escapeHtml(c.phone)}</div>
                            </div>
                            <div class="flex flex-col items-end gap-0.5">
                                <div class="text-[12px] font-extrabold" style="color:${m.text}">${fmt(c.ledger.balance)} ${CURRENCY}</div>
                                <span class="px-2 py-0.5 rounded-full text-[8.5px] font-bold" style="background:${m.badgeBg};color:${m.badgeText}">${m.label}</span>
                            </div>
                        </div>
                        <div class="h-px bg-[#C3C6CE]"></div>
                        <div class="grid grid-cols-3 gap-1.5">
                            <button type="button" data-demo-open-receipt="${c.id}" class="py-1.5 rounded-[10px] bg-[#006C4C] text-white text-[9.5px] font-bold cursor-pointer hover:opacity-90">سند قبض</button>
                            <button type="button" data-demo-open-invoice="${c.id}" class="py-1.5 rounded-[10px] bg-[#BA1A1A] text-white text-[9.5px] font-bold cursor-pointer hover:opacity-90">فاتورة</button>
                            <button type="button" data-demo-open-statement="${c.id}" class="py-1.5 rounded-[10px] bg-[#143250] text-white text-[9.5px] font-bold cursor-pointer hover:opacity-90">كشف حساب</button>
                        </div>
                    </div>
                `;
            }).join("");

        return `
            <div class="bg-[#FAF9FC] border-b border-[#C3C6CE] pt-7 pb-2 px-3 flex items-center justify-between shrink-0">
                <div class="flex items-center gap-2">
                    <div class="w-8 h-8 rounded-[9px] bg-[#143250] border border-[#C3C6CE] overflow-hidden shrink-0">
                        <img src="assets/app_logo.png" alt="" class="w-full h-full object-cover" />
                    </div>
                    <div class="flex flex-col leading-tight">
                        <span class="text-[14px] font-extrabold text-[#001D37]">العملاء</span>
                        <span class="text-[9.5px] font-semibold text-[#43474D]">${escapeHtml(demo.storeName)} • ${demo.customers.length} عملاء</span>
                    </div>
                </div>
            </div>

            <div class="p-2.5 flex flex-col gap-2 flex-1 overflow-hidden relative">
                <div class="flex items-center gap-1.5 px-2.5 py-1 rounded-xl bg-white border border-[#C3C6CE] shrink-0">
                    <span class="material-symbols-outlined text-sm text-[#016875]">search</span>
                    <input id="demoClientSearchInput" type="text" value="${escapeHtml(demo.clientSearch)}" placeholder="ابحث باسم العميل أو الرقم..." class="w-full border-0 bg-transparent p-0 text-[10.5px] focus:ring-0" />
                </div>

                <div class="flex items-center gap-1 overflow-x-auto pb-0.5 shrink-0">
                    ${chip("all", "الكل")}
                    ${chip("topDebt", "الأعلى ديناً")}
                    ${chip("credit", "له فلوس")}
                    ${chip("overdue", "متأخرون +30")}
                </div>

                <div class="flex-1 overflow-y-auto flex flex-col gap-2 pb-12 pr-0.5">
                    ${cardsHtml}
                </div>

                <button type="button" data-demo-add-customer title="إضافة عميل جديد" class="absolute bottom-2.5 left-2.5 w-11 h-11 rounded-full bg-[#143250] border-[3px] border-[#FAF9FC] shadow-lg text-white flex items-center justify-center cursor-pointer hover:scale-105 transition-transform">
                    <span class="material-symbols-outlined text-xl">person_add</span>
                </button>
            </div>

            ${renderBottomNav("clients")}
        `;
    }

    function renderTransactionCardHtml(tx) {
        const c = getCustomerById(tx.customerId);
        const customerName = c ? c.name : "عميل محذوف";

        if (tx.type === "receipt") {
            return `
                <div data-demo-tx-details="${tx.id}" class="p-2.5 rounded-2xl bg-white border-2 border-[#006C4C] flex flex-col gap-1.5 cursor-pointer hover:shadow-sm">
                    <div class="flex items-center justify-between">
                        <span class="px-2 py-0.5 rounded-lg bg-[#89F8C7] text-[#002114] font-mono text-[9.5px] font-bold" dir="ltr">#RC-${tx.number}</span>
                        <span class="font-mono text-[9.5px] text-[#43474D]" dir="ltr">${escapeHtml(tx.date)}</span>
                    </div>
                    <div class="flex items-center justify-between">
                        <span class="text-[11.5px] font-extrabold text-[#1A1C1E]">${escapeHtml(customerName)}</span>
                        <span class="text-[12.5px] font-extrabold text-[#006C4C]">${fmt(tx.amount)} ${CURRENCY}</span>
                    </div>
                </div>
            `;
        }

        const ledger = computeCustomerLedger(tx.customerId);
        const paid = ledger.invoicePaidMap.get(tx.id) || 0;
        const remaining = Math.max(0, tx.amount - paid);
        let statusBadge = `<span class="px-2 py-0.5 rounded-full bg-[#FFDAD5] text-[#930009] text-[8.5px] font-bold">لم يسدد</span>`;
        if (remaining === 0) {
            statusBadge = `<span class="px-2 py-0.5 rounded-full bg-[#89F8C7] text-[#002114] text-[8.5px] font-bold">مدفوع</span>`;
        } else if (paid > 0) {
            statusBadge = `<span class="px-2 py-0.5 rounded-full bg-amber-100 text-amber-800 text-[8.5px] font-bold">مسدد جزئياً</span>`;
        }

        return `
            <div data-demo-tx-details="${tx.id}" class="p-2.5 rounded-2xl bg-white border-2 border-[#BA1A1A] flex flex-col gap-1.5 cursor-pointer hover:shadow-sm">
                <div class="flex items-center justify-between">
                    <span class="px-2 py-0.5 rounded-lg bg-[#FFDAD5] text-[#930009] font-mono text-[9.5px] font-bold" dir="ltr">#INV-${tx.number}</span>
                    <span class="font-mono text-[9.5px] text-[#43474D]" dir="ltr">${escapeHtml(tx.date)}</span>
                </div>
                <div class="flex items-center justify-between">
                    <span class="text-[11.5px] font-extrabold text-[#1A1C1E]">${escapeHtml(customerName)}</span>
                    ${statusBadge}
                </div>
                <div class="rounded-xl bg-[#EEEDF0] p-1.5 grid grid-cols-3 text-center divide-x divide-x-reverse divide-[#C3C6CE]">
                    <div><div class="text-[8px] text-[#43474D]">الإجمالي</div><div class="text-[10px] font-extrabold text-[#1A1C1E]">${fmt(tx.amount)}</div></div>
                    <div><div class="text-[8px] text-[#43474D]">المدفوع</div><div class="text-[10px] font-extrabold text-[#006C4C]">${fmt(paid)}</div></div>
                    <div><div class="text-[8px] text-[#43474D]">المتبقي</div><div class="text-[10px] font-extrabold text-[#BA1A1A]">${fmt(remaining)}</div></div>
                </div>
            </div>
        `;
    }

    function renderTransactionsPage() {
        const q = demo.txSearch.trim().toLowerCase();
        const filtered = demo.transactions.filter((tx) => {
            if (!q) return true;
            const c = getCustomerById(tx.customerId);
            const code = tx.type === "invoice" ? `inv-${tx.number}` : `rc-${tx.number}`;
            return (c && c.name.toLowerCase().includes(q)) || code.includes(q);
        });

        const listHtml = filtered.length === 0
            ? `<div class="py-10 text-center text-[11px] font-bold text-[#73777E]">لا توجد حركات مسجلة</div>`
            : filtered.map(renderTransactionCardHtml).join("");

        return `
            <div class="bg-[#FAF9FC] border-b border-[#C3C6CE] pt-7 pb-2 px-3 flex items-center gap-2 shrink-0">
                <div class="w-8 h-8 rounded-[9px] bg-[#143250] border border-[#C3C6CE] overflow-hidden shrink-0">
                    <img src="assets/app_logo.png" alt="" class="w-full h-full object-cover" />
                </div>
                <div class="flex flex-col leading-tight">
                    <span class="text-[14px] font-extrabold text-[#001D37]">الحركات</span>
                    <span class="text-[9.5px] font-semibold text-[#43474D]">${demo.transactions.length} حركات — اضغط على أي حركة للتفاصيل أو الحذف</span>
                </div>
            </div>

            <div class="p-2.5 flex flex-col gap-2 flex-1 overflow-hidden">
                <div class="flex items-center gap-1.5 px-2.5 py-1 rounded-xl bg-white border border-[#C3C6CE] shrink-0">
                    <span class="material-symbols-outlined text-sm text-[#016875]">search</span>
                    <input id="demoTxSearchInput" type="text" value="${escapeHtml(demo.txSearch)}" placeholder="ابحث بالعميل أو رقم الحركة..." class="w-full border-0 bg-transparent p-0 text-[10.5px] focus:ring-0" />
                </div>
                <div class="flex-1 overflow-y-auto flex flex-col gap-2 pb-2 pr-0.5">
                    ${listHtml}
                </div>
            </div>

            ${renderBottomNav("transactions")}
        `;
    }

    function renderStatementPage() {
        const customer = getCustomerById(demo.statementCustomerId) || demo.customers[0];
        if (!customer) {
            return `<div class="p-6 text-center text-xs font-bold">أضف عميلاً أولاً لعرض كشف الحساب</div>${renderBottomNav("clients")}`;
        }

        const ledger = computeCustomerLedger(customer.id);
        const meta = getBalanceMeta(ledger.balance);

        let txs = demo.transactions.filter((t) => t.customerId === customer.id);
        if (demo.statementUnpaidOnly) {
            txs = txs.filter((t) => t.type === "invoice" && (t.amount - (ledger.invoicePaidMap.get(t.id) || 0)) > 0);
        }

        const listHtml = txs.length === 0
            ? `<div class="py-8 text-center text-[10.5px] font-bold text-[#73777E]">لا توجد حركات مطابقة حاليًا</div>`
            : txs.map(renderTransactionCardHtml).join("");

        return `
            <div class="bg-[#FAF9FC] border-b border-[#C3C6CE] pt-7 pb-2 px-3 flex items-center gap-2 shrink-0">
                <button type="button" data-demo-nav="clients" class="w-7 h-7 rounded-full bg-[#EEEDF0] text-[#1A1C1E] flex items-center justify-center shrink-0 cursor-pointer">
                    <span class="material-symbols-outlined text-sm">arrow_forward</span>
                </button>
                <div class="flex flex-col leading-tight">
                    <span class="text-[13.5px] font-extrabold text-[#001D37]">كشف حساب العميل</span>
                    <span class="text-[9.5px] text-[#43474D]">${escapeHtml(customer.name)}</span>
                </div>
            </div>

            <div class="p-2.5 flex flex-col gap-2 flex-1 overflow-hidden">
                <!-- بطاقة الرصيد المستحق الحقيقية -->
                <div class="rounded-[16px] overflow-hidden flex items-stretch h-[58px] shrink-0" style="background:${meta.border}">
                    <div class="w-12 text-white flex items-center justify-center shrink-0" style="background:${meta.accent}">
                        <span class="material-symbols-outlined text-xl">account_balance_wallet</span>
                    </div>
                    <div class="flex-1 px-3 flex items-center justify-between">
                        <span class="px-2 py-0.5 rounded-full bg-white/20 text-white text-[9px] font-bold">${meta.label}</span>
                        <span class="text-[14.5px] font-extrabold text-white">${fmt(ledger.balance)} ${CURRENCY}</span>
                    </div>
                </div>

                <!-- شريط التاريخ + زر غير المسددة التفاعلي -->
                <div class="grid grid-cols-3 gap-1.5 shrink-0">
                    <div>
                        <div class="text-[8.5px] font-bold text-[#43474D] px-1">من</div>
                        <div class="py-1.5 rounded-[10px] bg-white border border-[#C3C6CE] font-mono text-[9px] font-bold text-center" dir="ltr">2026/10/01</div>
                    </div>
                    <div>
                        <div class="text-[8.5px] font-bold text-[#43474D] px-1">إلى</div>
                        <div class="py-1.5 rounded-[10px] bg-white border border-[#C3C6CE] font-mono text-[9px] font-bold text-center" dir="ltr">${todayStr()}</div>
                    </div>
                    <div>
                        <div class="text-[8.5px] font-bold text-[#43474D] px-1">الحالة</div>
                        <button type="button" data-demo-toggle-unpaid class="w-full py-1.5 rounded-[10px] text-[9px] font-bold text-center cursor-pointer transition-colors ${demo.statementUnpaidOnly ? "bg-[#BA1A1A] text-white border border-[#BA1A1A]" : "bg-white border border-[#C3C6CE] text-[#43474D]"}">غير المسددة</button>
                    </div>
                </div>

                <div class="flex items-center justify-between shrink-0">
                    <span class="text-[11.5px] font-extrabold text-[#001D37]">تفاصيل الحركات</span>
                    <span class="px-2 py-0.5 rounded-lg bg-[#EEEDF0] text-[9px] font-bold text-[#43474D]">${txs.length} حركات</span>
                </div>

                <div class="flex-1 overflow-y-auto flex flex-col gap-2 pb-1 pr-0.5">
                    ${listHtml}
                </div>
            </div>

            <!-- زر تصدير PDF الحقيقي الثابت بالأسفل -->
            <div class="p-2.5 bg-[#FAF9FC] border-t border-[#C3C6CE] shrink-0">
                <button type="button" data-demo-export-statement-pdf class="w-full py-2.5 rounded-[12px] bg-[#001D37] text-white text-xs font-extrabold flex items-center justify-center gap-1.5 cursor-pointer hover:opacity-95">
                    <span class="material-symbols-outlined text-sm">picture_as_pdf</span>
                    <span>تصدير PDF</span>
                </button>
            </div>
        `;
    }

    function renderSettingsPage() {
        return `
            <div class="bg-[#FAF9FC] border-b border-[#C3C6CE] pt-7 pb-2 px-3 flex items-center gap-2 shrink-0">
                <div class="w-8 h-8 rounded-[9px] bg-[#143250] border border-[#C3C6CE] overflow-hidden shrink-0">
                    <img src="assets/app_logo.png" alt="" class="w-full h-full object-cover" />
                </div>
                <div class="flex flex-col leading-tight">
                    <span class="text-[14px] font-extrabold text-[#001D37]">الإعدادات</span>
                    <span class="text-[9.5px] font-semibold text-[#43474D]">إدارة المتجر والاشتراك والنسخ</span>
                </div>
            </div>

            <div class="p-2.5 flex flex-col gap-2.5 flex-1 overflow-y-auto">
                <!-- ملف المتجر -->
                <div class="flex flex-col gap-1">
                    <span class="text-[9.5px] font-bold text-[#43474D] px-1">ملف المتجر</span>
                    <div class="p-2.5 rounded-2xl bg-white border border-[#C3C6CE] flex flex-col gap-2">
                        <div class="flex items-center gap-2.5">
                            <div class="w-10 h-10 rounded-xl bg-[#143250] border border-[#C3C6CE] overflow-hidden shrink-0">
                                <img src="assets/app_logo.png" alt="" class="w-full h-full object-cover" />
                            </div>
                            <div class="flex-1 leading-tight">
                                <div class="text-[8.5px] text-[#43474D]">اسم المتجر</div>
                                <div class="text-[11.5px] font-extrabold text-[#001D37]">${escapeHtml(demo.storeName)}</div>
                                <div class="flex items-center gap-1.5 mt-0.5">
                                    <span class="text-[8.5px] text-[#43474D]">رقم المتجر</span>
                                    <span class="px-1.5 py-0.5 rounded-md bg-[#89F8C7] text-[#002114] font-mono text-[8.5px] font-extrabold" dir="ltr">${demo.storeCode}</span>
                                </div>
                            </div>
                        </div>
                        <button type="button" data-demo-change-pass class="py-1.5 rounded-[10px] bg-[#89F8C7] border border-[#006C4C] text-[#002114] text-center text-[10px] font-extrabold cursor-pointer">تغيير الرمز</button>
                    </div>
                </div>

                <!-- بيانات الاشتراك -->
                <div class="flex flex-col gap-1">
                    <span class="text-[9.5px] font-bold text-[#43474D] px-1">بيانات الاشتراك</span>
                    <div class="p-2.5 rounded-2xl bg-white border border-[#C3C6CE] flex flex-col gap-2">
                        <div class="flex items-center justify-between">
                            <div class="flex items-center gap-2">
                                <span class="w-8 h-8 rounded-xl bg-[#89F8C7] text-[#002114] flex items-center justify-center"><span class="material-symbols-outlined text-base">workspace_premium</span></span>
                                <div class="leading-tight">
                                    <div class="text-[8.5px] text-[#43474D]">نوع الباقة</div>
                                    <div class="text-[11px] font-extrabold text-[#001D37]">اشتراك سنوي</div>
                                </div>
                            </div>
                            <span class="px-2 py-0.5 rounded-lg bg-[#89F8C7] text-[#002114] text-[9px] font-extrabold">نشط</span>
                        </div>
                        <div class="rounded-xl bg-[#EEEDF0] py-1.5 px-2 grid grid-cols-3 text-center text-[8.5px]">
                            <div><div class="text-[#43474D]">البداية</div><div class="font-mono font-bold" dir="ltr">2026/01/01</div></div>
                            <div><div class="text-[#43474D]">الانتهاء</div><div class="font-mono font-bold" dir="ltr">2027/01/01</div></div>
                            <div><div class="text-[#43474D]">المتبقي</div><div class="font-extrabold text-[#006C4C]">340 يوماً</div></div>
                        </div>
                        <button type="button" data-demo-refresh-sub class="py-1.5 rounded-[10px] bg-white border border-[#016875] text-[#016875] text-center text-[9.5px] font-extrabold cursor-pointer">تحديث حالة الاشتراك</button>
                    </div>
                </div>

                <!-- إدارة البيانات -->
                <div class="flex flex-col gap-1">
                    <span class="text-[9.5px] font-bold text-[#43474D] px-1">إدارة البيانات</span>
                    <div class="rounded-2xl bg-white border border-[#C3C6CE] overflow-hidden divide-y divide-[#C3C6CE]">
                        <div>
                            <button type="button" data-demo-cloud-sync class="w-full text-right px-2.5 py-2 flex items-center justify-between cursor-pointer hover:bg-[#FAF9FC]">
                                <div class="flex items-center gap-2">
                                    <span class="w-7 h-7 rounded-lg bg-[#89F8C7] text-[#002114] flex items-center justify-center"><span class="material-symbols-outlined text-sm">cloud_upload</span></span>
                                    <div class="leading-tight">
                                        <div class="text-[10px] font-extrabold text-[#1A1C1E]">مزامنة سحابية</div>
                                        <div class="text-[7.5px] text-[#43474D]">حفظ حساباتك بأمان على الإنترنت لحمايتها من الضياع</div>
                                    </div>
                                </div>
                                <span class="material-symbols-outlined text-sm text-[#43474D]">chevron_left</span>
                            </button>
                            <div class="bg-[#EEEDF0] px-2.5 py-1 flex items-center justify-between text-[8px]">
                                <span class="font-bold text-[#006C4C]">✓ آخر نسخة محفوظة</span>
                                <span class="font-mono text-[#43474D]" dir="ltr">${todayStr()}</span>
                            </div>
                        </div>
                        <button type="button" data-demo-local-backup class="w-full text-right px-2.5 py-2 flex items-center justify-between cursor-pointer hover:bg-[#FAF9FC]">
                            <div class="flex items-center gap-2">
                                <span class="w-7 h-7 rounded-lg bg-[#89F8C7] text-[#002114] flex items-center justify-center"><span class="material-symbols-outlined text-sm">save</span></span>
                                <div class="leading-tight">
                                    <div class="text-[10px] font-extrabold text-[#1A1C1E]">نسخ قاعدة بيانات محلية</div>
                                    <div class="text-[7.5px] text-[#43474D]">تنزيل نسخة من حساباتك وحفظها أو إرسالها</div>
                                </div>
                            </div>
                            <span class="material-symbols-outlined text-sm text-[#43474D]">chevron_left</span>
                        </button>
                        <button type="button" data-demo-all-debts-pdf class="w-full text-right px-2.5 py-2 flex items-center justify-between bg-[#FFF5F4] hover:bg-[#FFEBE8] cursor-pointer">
                            <div class="flex items-center gap-2">
                                <span class="w-7 h-7 rounded-lg bg-[#FFDAD5] text-[#BA1A1A] flex items-center justify-center"><span class="material-symbols-outlined text-sm">summarize</span></span>
                                <div class="leading-tight">
                                    <div class="text-[10px] font-extrabold text-[#BA1A1A]">تقرير أرصدة جميع العملاء</div>
                                    <div class="text-[7.5px] text-[#43474D]">تقرير جاهز للطباعة بكل من عليه دين ومن له فلوس</div>
                                </div>
                            </div>
                            <span class="material-symbols-outlined text-sm text-[#BA1A1A]">chevron_left</span>
                        </button>
                    </div>
                </div>

                <!-- قسم 4: رسائل التطبيق (قوالب الرسائل + المتغيرات + المحرر + حفظ/استعادة) -->
                <div class="flex flex-col gap-1">
                    <span class="text-[9.5px] font-bold text-[#43474D] px-1">رسائل التطبيق</span>
                    <div class="p-2.5 rounded-2xl bg-white border border-[#C3C6CE] flex flex-col gap-2">
                        <div class="flex items-center gap-2">
                            <span class="w-7 h-7 rounded-lg bg-[#89F8C7] text-[#002114] flex items-center justify-center"><span class="material-symbols-outlined text-sm">chat</span></span>
                            <div class="leading-tight">
                                <div class="text-[10px] font-extrabold text-[#1A1C1E]">قوالب الرسائل المرسلة</div>
                                <div class="text-[7.5px] text-[#43474D]">اختر نوع الرسالة وعدّل نصها كما تحب</div>
                            </div>
                        </div>
                        <div class="h-px bg-[#C3C6CE]"></div>
                        <div class="grid grid-cols-3 gap-1.5 text-[8.5px] font-bold">
                            <button type="button" data-demo-tpl-tab="receipt" class="py-1.5 rounded-xl flex flex-col items-center gap-0.5 cursor-pointer ${activeTemplateTab === "receipt" ? "bg-[#89F8C7] border border-[#006C4C] text-[#002114]" : "bg-white border border-[#C3C6CE] text-[#43474D]"}">
                                <span class="material-symbols-outlined text-sm">payments</span>
                                <span>سند القبض</span>
                            </button>
                            <button type="button" data-demo-tpl-tab="invoice" class="py-1.5 rounded-xl flex flex-col items-center gap-0.5 cursor-pointer ${activeTemplateTab === "invoice" ? "bg-[#89F8C7] border border-[#006C4C] text-[#002114]" : "bg-white border border-[#C3C6CE] text-[#43474D]"}">
                                <span class="material-symbols-outlined text-sm">receipt_long</span>
                                <span>الفاتورة</span>
                            </button>
                            <button type="button" data-demo-tpl-tab="customer" class="py-1.5 rounded-xl flex flex-col items-center gap-0.5 cursor-pointer ${activeTemplateTab === "customer" ? "bg-[#89F8C7] border border-[#006C4C] text-[#002114]" : "bg-white border border-[#C3C6CE] text-[#43474D]"}">
                                <span class="material-symbols-outlined text-sm">person</span>
                                <span>تفاصيل العميل</span>
                            </button>
                        </div>
                        <div class="text-[9.5px] font-extrabold text-[#001D37]">${activeTemplateTab === "receipt" ? "قالب رسالة سند القبض" : activeTemplateTab === "invoice" ? "قالب رسالة الفاتورة" : "قالب رسالة تفاصيل العميل"}</div>
                        <div class="flex flex-wrap gap-1 text-[8px] font-bold">
                            <span class="px-1.5 py-0.5 rounded-md bg-[#EEEDF0] border border-[#C3C6CE] text-[#001D37]">{اسم_العميل}</span>
                            <span class="px-1.5 py-0.5 rounded-md bg-[#EEEDF0] border border-[#C3C6CE] text-[#001D37]">{المبلغ}</span>
                            <span class="px-1.5 py-0.5 rounded-md bg-[#EEEDF0] border border-[#C3C6CE] text-[#001D37]">{اسم_المتجر}</span>
                        </div>
                        <div class="p-2 rounded-xl bg-[#EEEDF0] border border-[#C3C6CE] text-[8.5px] text-[#1A1C1E] leading-relaxed">
                            ${activeTemplateTab === "receipt" ? "مرحباً {اسم_العميل}، تم استلام مبلغ {المبلغ} ر.ي في {اسم_المتجر}." : activeTemplateTab === "invoice" ? "مرحباً {اسم_العميل}، تم تسجيل فاتورة بقيمة {المبلغ} ر.ي في {اسم_المتجر}." : "مرحباً {اسم_العميل}، رصيدكم الحالي لدى {اسم_المتجر} هو {الرصيد} ر.ي."}
                        </div>
                        <div class="grid grid-cols-2 gap-1.5 text-[8.5px] font-extrabold">
                            <button type="button" data-demo-save-tpl class="py-1.5 rounded-xl bg-[#89F8C7] border border-[#006C4C] text-[#002114] cursor-pointer">حفظ القالب</button>
                            <button type="button" data-demo-reset-tpl class="py-1.5 rounded-xl bg-white border border-[#C3C6CE] text-[#43474D] cursor-pointer">الرجوع للنص الأصلي</button>
                        </div>
                    </div>
                </div>

                <!-- قسم 5: إعدادات التطبيق (تسجيل الخروج) -->
                <div class="flex flex-col gap-1">
                    <span class="text-[9.5px] font-bold text-[#43474D] px-1">إعدادات التطبيق</span>
                    <div class="rounded-2xl bg-white border border-[#C3C6CE] overflow-hidden">
                        <button type="button" data-demo-logout class="w-full text-right px-2.5 py-2 flex items-center justify-between cursor-pointer hover:bg-[#FAF9FC]">
                            <div class="flex items-center gap-2">
                                <span class="w-7 h-7 rounded-lg bg-[#89F8C7] text-[#002114] flex items-center justify-center"><span class="material-symbols-outlined text-sm">logout</span></span>
                                <span class="text-[10px] font-extrabold text-[#1A1C1E]">تسجيل الخروج</span>
                            </div>
                            <span class="material-symbols-outlined text-sm text-[#43474D]">chevron_left</span>
                        </button>
                    </div>
                </div>

                <!-- قسم 6: معلومات التطبيق -->
                <div class="flex flex-col gap-1">
                    <span class="text-[9.5px] font-bold text-[#43474D] px-1">معلومات التطبيق</span>
                    <div class="rounded-2xl bg-white border border-[#C3C6CE] overflow-hidden divide-y divide-[#C3C6CE]">
                        <div class="px-2.5 py-2 flex items-center justify-between">
                            <div class="flex items-center gap-2">
                                <span class="w-7 h-7 rounded-lg bg-[#89F8C7] text-[#002114] flex items-center justify-center"><span class="material-symbols-outlined text-sm">info</span></span>
                                <span class="text-[10px] font-extrabold text-[#1A1C1E]">إصدار التطبيق</span>
                            </div>
                            <span class="px-2 py-0.5 rounded-md bg-[#EEEDF0] border border-[#C3C6CE] font-mono text-[8.5px] font-bold text-[#43474D]" dir="ltr">v1.0</span>
                        </div>
                        <button type="button" data-demo-contact="الدعم الفني" class="w-full text-right px-2.5 py-2 flex items-center justify-between cursor-pointer hover:bg-[#FAF9FC]">
                            <div class="flex items-center gap-2">
                                <span class="w-7 h-7 rounded-lg bg-[#89F8C7] text-[#002114] flex items-center justify-center"><span class="material-symbols-outlined text-sm">support_agent</span></span>
                                <span class="text-[10px] font-extrabold text-[#1A1C1E]">تواصل مع الدعم الفني</span>
                            </div>
                            <span class="material-symbols-outlined text-sm text-[#43474D]">chevron_left</span>
                        </button>
                    </div>
                </div>

                <!-- قسم 7: إدارة الحساب (حذف الحساب) -->
                <div class="flex flex-col gap-1 pb-2">
                    <span class="text-[9.5px] font-bold text-[#43474D] px-1">إدارة الحساب</span>
                    <div class="rounded-2xl bg-white border border-[#BA1A1A] overflow-hidden">
                        <button type="button" data-demo-delete-account class="w-full text-right px-2.5 py-2 flex items-center justify-between cursor-pointer hover:bg-[#FFF5F4]">
                            <div class="flex items-center gap-2">
                                <span class="w-7 h-7 rounded-lg bg-[#FFDAD5] text-[#BA1A1A] flex items-center justify-center"><span class="material-symbols-outlined text-sm">delete_forever</span></span>
                                <span class="text-[10px] font-extrabold text-[#BA1A1A]">حذف الحساب</span>
                            </div>
                            <span class="material-symbols-outlined text-sm text-[#BA1A1A]">chevron_left</span>
                        </button>
                    </div>
                </div>
            </div>

            ${renderBottomNav("settings")}
        `;
    }

    // ========================================================================
    // النوافذ المنبثقة التفاعلية الحقيقية (Popups داخل الجوال)
    // ========================================================================
    function renderModal() {
        if (!demo.modal) return "";
        const m = demo.modal;

        if (m.type === "invoice") {
            const c = getCustomerById(m.customerId);
            const itemsTotal = draftInvoiceItems.reduce((sum, it) => sum + (it.qty * it.price), 0);
            const itemsHtml = draftInvoiceItems.map((it, idx) => `
                <div class="grid grid-cols-12 items-center text-[8.5px] py-1 px-1.5 border-t border-[#C3C6CE] text-center">
                    <span class="col-span-4 text-right font-bold truncate">${escapeHtml(it.name)}</span>
                    <span class="col-span-2">${it.qty}</span>
                    <span class="col-span-2">${fmt(it.price)}</span>
                    <span class="col-span-2 font-extrabold text-[#BA1A1A]">${fmt(it.qty * it.price)}</span>
                    <button type="button" data-demo-remove-item="${idx}" class="col-span-2 text-[#BA1A1A] font-extrabold cursor-pointer">حذف</button>
                </div>
            `).join("");

            return `
                <div class="absolute inset-0 z-30 bg-black/55 p-3 pt-7 flex items-center justify-center">
                    <form id="demoInvoiceForm" class="w-full max-h-full rounded-[22px] bg-[#FAF9FC] border border-[#C3C6CE] p-3 flex flex-col gap-2 shadow-2xl overflow-hidden">
                        <!-- 1. رأس النافذة المنبثقة (AddInvoiceControl.xaml) -->
                        <div class="flex items-center justify-between shrink-0">
                            <div>
                                <div class="text-xs font-extrabold text-[#001D37]">إضافة فاتورة</div>
                                <div class="text-[8.5px] text-[#43474D]">تسجيل فاتورة مبيعات أو دين جديد</div>
                            </div>
                            <button type="button" data-demo-close-modal class="w-7 h-7 rounded-full bg-[#EEEDF0] text-[#1A1C1E] flex items-center justify-center cursor-pointer"><span class="material-symbols-outlined text-sm">close</span></button>
                        </div>

                        <!-- 2. محتوى النموذج القابل للتمرير بدون شريط تمرير -->
                        <div class="flex-1 overflow-y-auto flex flex-col gap-2">
                            <div class="flex flex-col items-center text-center gap-0.5">
                                <span class="w-10 h-10 rounded-[13px] bg-[#BA1A1A] text-white flex items-center justify-center">
                                    <span class="material-symbols-outlined text-xl">receipt_long</span>
                                </span>
                                <span class="text-[11.5px] font-extrabold text-[#BA1A1A]">فاتورة جديدة</span>
                                <span class="text-[8.5px] text-[#43474D]">حدد نوع الفاتورة وأدخل البيانات المطلوبة</span>
                            </div>

                            <div class="p-2 rounded-[14px] bg-white border border-[#C3C6CE]">
                                <div class="flex items-center gap-1 text-[9px] font-bold text-[#1A1C1E] mb-1">
                                    <span class="material-symbols-outlined text-xs text-[#BA1A1A]">person</span>
                                    <span>اسم العميل</span>
                                </div>
                                <div class="px-2.5 py-1.5 rounded-[10px] bg-[#EEEDF0] border border-[#C3C6CE] text-[10.5px] font-extrabold text-[#001D37]">${escapeHtml(c?.name || "")}</div>
                            </div>

                            <div class="grid grid-cols-2 gap-1.5">
                                <button type="button" data-demo-inv-mode="quick" class="py-2 rounded-[12px] text-[9.5px] font-bold cursor-pointer ${!draftInvoiceDetailed ? "bg-[#BA1A1A] text-white" : "bg-white border border-[#C3C6CE] text-[#1A1C1E]"}">فاتورة سريعة</button>
                                <button type="button" data-demo-inv-mode="detailed" class="py-2 rounded-[12px] text-[9.5px] font-bold cursor-pointer ${draftInvoiceDetailed ? "bg-[#BA1A1A] text-white" : "bg-white border border-[#C3C6CE] text-[#1A1C1E]"}">فاتورة تفصيلية</button>
                            </div>

                            ${!draftInvoiceDetailed ? `
                                <div class="p-2.5 rounded-[14px] bg-white border border-[#C3C6CE]">
                                    <div class="flex items-center gap-1 text-[9.5px] font-bold text-[#1A1C1E] mb-1">
                                        <span class="material-symbols-outlined text-xs text-[#BA1A1A]">payments</span>
                                        <span>القيمة</span>
                                    </div>
                                    <div class="flex items-center gap-1.5 rounded-[10px] bg-[#EEEDF0] border border-[#C3C6CE] px-2.5 py-1">
                                        <input id="demoInvoiceAmount" type="number" min="1" required placeholder="0" class="w-full border-0 bg-transparent p-0 text-xs font-mono font-extrabold focus:ring-0" />
                                        <span class="text-[10px] font-extrabold text-[#BA1A1A] shrink-0">${CURRENCY}</span>
                                    </div>
                                </div>
                            ` : `
                                <div class="p-2.5 rounded-[14px] bg-white border border-[#C3C6CE] flex flex-col gap-1.5">
                                    <div class="text-[10px] font-extrabold text-[#BA1A1A]">إضافة صنف</div>
                                    <input id="demoItemName" type="text" placeholder="اسم المنتج (مثال: كابل شحن سريع)" class="w-full rounded-[10px] bg-[#EEEDF0] border-[#C3C6CE] text-[9.5px] py-1.5 px-2" />
                                    <div class="grid grid-cols-2 gap-1.5">
                                        <input id="demoItemQty" type="number" min="1" value="1" placeholder="الكمية" class="w-full rounded-[10px] bg-[#EEEDF0] border-[#C3C6CE] text-[9.5px] py-1.5 px-2" />
                                        <input id="demoItemPrice" type="number" min="1" placeholder="سعر الصنف" class="w-full rounded-[10px] bg-[#EEEDF0] border-[#C3C6CE] text-[9.5px] py-1.5 px-2" />
                                    </div>
                                    <button type="button" data-demo-add-item class="py-1.5 rounded-[10px] bg-[#FFDAD5] border border-[#BA1A1A] text-[#BA1A1A] text-[9.5px] font-extrabold cursor-pointer">+ إضافة</button>
                                    ${draftInvoiceItems.length > 0 ? `
                                        <div class="rounded-xl border border-[#C3C6CE] overflow-hidden mt-1">
                                            <div class="grid grid-cols-12 bg-[#EEEDF0] text-[8px] font-bold text-[#43474D] py-1 px-1.5 text-center">
                                                <span class="col-span-4 text-right">المنتج</span><span class="col-span-2">كمية</span><span class="col-span-2">سعر</span><span class="col-span-2">إجمالي</span><span class="col-span-2 text-[#BA1A1A]">حذف</span>
                                            </div>
                                            ${itemsHtml}
                                            <div class="bg-[#FFF1F0] px-2 py-1.5 flex justify-between text-[9.5px] font-extrabold">
                                                <span>الإجمالي الكلي</span><span class="text-[#BA1A1A]">${fmt(itemsTotal)} ${CURRENCY}</span>
                                            </div>
                                        </div>
                                    ` : ""}
                                </div>
                            `}

                            <div class="p-2.5 rounded-[14px] bg-white border border-[#C3C6CE]">
                                <div class="flex items-center gap-1 text-[9.5px] font-bold text-[#1A1C1E] mb-1">
                                    <span class="material-symbols-outlined text-xs text-[#BA1A1A]">notes</span>
                                    <span>ملاحظات</span>
                                </div>
                                <input id="demoInvoiceNotes" type="text" placeholder="أضف تفاصيل إضافية أو وصفاً مختصراً..." class="w-full rounded-[10px] bg-[#EEEDF0] border-[#C3C6CE] text-[9.5px] py-1.5 px-2" />
                            </div>
                        </div>

                        <!-- 3. زر الحفظ الثابت بالأسفل -->
                        <button type="submit" class="shrink-0 py-2.5 rounded-[12px] bg-[#BA1A1A] text-white text-xs font-extrabold flex items-center justify-center gap-1.5 cursor-pointer">
                            <span class="material-symbols-outlined text-sm">check_circle</span>
                            <span>حفظ</span>
                        </button>
                    </form>
                </div>
            `;
        }

        if (m.type === "receipt") {
            const c = getCustomerById(m.customerId);
            return `
                <div class="absolute inset-0 z-30 bg-black/55 p-3 pt-7 flex items-center justify-center">
                    <form id="demoReceiptForm" class="w-full max-h-full rounded-[22px] bg-[#FAF9FC] border border-[#C3C6CE] p-3 flex flex-col gap-2 shadow-2xl overflow-hidden">
                        <!-- 1. رأس النافذة (AddPaymentBondControl.xaml) -->
                        <div class="flex items-center justify-between shrink-0">
                            <div>
                                <div class="text-xs font-extrabold text-[#001D37]">إضافة سند قبض</div>
                                <div class="text-[8.5px] text-[#43474D]">تسجيل دفعة مالية مستلمة</div>
                            </div>
                            <button type="button" data-demo-close-modal class="w-7 h-7 rounded-full bg-[#EEEDF0] text-[#1A1C1E] flex items-center justify-center cursor-pointer"><span class="material-symbols-outlined text-sm">close</span></button>
                        </div>

                        <!-- 2. محتوى النموذج -->
                        <div class="flex-1 overflow-y-auto flex flex-col gap-2">
                            <div class="flex flex-col items-center text-center gap-0.5">
                                <span class="w-10 h-10 rounded-[13px] bg-[#006C4C] text-white flex items-center justify-center">
                                    <span class="material-symbols-outlined text-xl">payments</span>
                                </span>
                                <span class="text-[11.5px] font-extrabold text-[#006C4C]">سند قبض جديد</span>
                                <span class="text-[8.5px] text-[#43474D]">سجّل المبلغ المستلم وأضف بيانات السند</span>
                            </div>

                            <div class="p-2.5 rounded-[16px] bg-white border border-[#C3C6CE] flex flex-col gap-2">
                                <div>
                                    <div class="flex items-center gap-1 text-[9.5px] font-bold text-[#1A1C1E] mb-1">
                                        <span class="material-symbols-outlined text-xs text-[#006C4C]">person</span>
                                        <span>اسم العميل</span>
                                    </div>
                                    <div class="px-2.5 py-1.5 rounded-[10px] bg-[#EEEDF0] border border-[#C3C6CE] text-[10.5px] font-extrabold text-[#001D37]">${escapeHtml(c?.name || "")}</div>
                                </div>
                                <div>
                                    <div class="flex items-center gap-1 text-[9.5px] font-bold text-[#1A1C1E] mb-1">
                                        <span class="material-symbols-outlined text-xs text-[#006C4C]">payments</span>
                                        <span>قيمة السند</span>
                                    </div>
                                    <div class="flex items-center gap-1.5 rounded-[10px] bg-[#EEEDF0] border border-[#C3C6CE] px-2.5 py-1">
                                        <input id="demoReceiptAmount" type="number" min="1" required placeholder="0" class="w-full border-0 bg-transparent p-0 text-xs font-mono font-extrabold focus:ring-0" />
                                        <span class="text-[10px] font-extrabold text-[#006C4C] shrink-0">${CURRENCY}</span>
                                    </div>
                                </div>
                                <div>
                                    <div class="flex items-center gap-1 text-[9.5px] font-bold text-[#1A1C1E] mb-1">
                                        <span class="material-symbols-outlined text-xs text-[#006C4C]">notes</span>
                                        <span>ملاحظات</span>
                                    </div>
                                    <input id="demoReceiptNotes" type="text" placeholder="مثال: دفعة من حساب فاتورة المشتريات..." class="w-full rounded-[10px] bg-[#EEEDF0] border-[#C3C6CE] text-[9.5px] py-1.5 px-2" />
                                </div>
                            </div>
                        </div>

                        <!-- 3. زر الحفظ الأخضر الثابت بالأسفل -->
                        <button type="submit" class="shrink-0 py-2.5 rounded-[12px] bg-[#006C4C] text-white text-xs font-extrabold flex items-center justify-center gap-1.5 cursor-pointer">
                            <span class="material-symbols-outlined text-sm">check_circle</span>
                            <span>حفظ</span>
                        </button>
                    </form>
                </div>
            `;
        }

        if (m.type === "customerForm") {
            const editing = m.customerId ? getCustomerById(m.customerId) : null;
            return `
                <div class="absolute inset-0 z-30 bg-black/55 p-3 pt-7 flex items-center justify-center">
                    <form id="demoCustomerForm" class="w-full max-h-full rounded-[22px] bg-[#FAF9FC] border border-[#C3C6CE] p-3 flex flex-col gap-2 shadow-2xl overflow-hidden">
                        <!-- 1. رأس النافذة (AddEditCustomerControl.xaml) -->
                        <div class="flex items-center justify-between shrink-0">
                            <div>
                                <div class="text-xs font-extrabold text-[#001D37]">${editing ? "تعديل العميل" : "إضافة عميل"}</div>
                                <div class="text-[8.5px] text-[#43474D]">${editing ? "تحديث بيانات العميل في السجل" : "تسجيل عميل جديد في السجل"}</div>
                            </div>
                            <button type="button" data-demo-close-modal class="w-7 h-7 rounded-full bg-[#EEEDF0] text-[#1A1C1E] flex items-center justify-center cursor-pointer"><span class="material-symbols-outlined text-sm">close</span></button>
                        </div>

                        <!-- 2. محتوى النموذج -->
                        <div class="flex-1 overflow-y-auto flex flex-col gap-2">
                            <div class="flex flex-col items-center text-center gap-0.5">
                                <span class="w-10 h-10 rounded-[13px] bg-[#143250] text-white flex items-center justify-center">
                                    <span class="material-symbols-outlined text-xl">person_add</span>
                                </span>
                                <span class="text-[11.5px] font-extrabold text-[#001D37]">${editing ? "تعديل بيانات العميل" : "عميل جديد"}</span>
                                <span class="text-[8.5px] text-[#43474D]">أدخل بيانات العميل لفتح حساب له</span>
                            </div>

                            <div class="p-2.5 rounded-[16px] bg-white border border-[#C3C6CE] flex flex-col gap-2">
                                <div>
                                    <label class="block text-[9.5px] font-bold text-[#1A1C1E] mb-1">اسم العميل</label>
                                    <input id="demoCustName" type="text" required value="${escapeHtml(editing?.name || "")}" placeholder="مثال: خالد العتيبي" class="w-full rounded-[10px] bg-[#EEEDF0] border-[#C3C6CE] text-[10.5px] py-1.5 px-2" />
                                </div>
                                <div>
                                    <div class="flex justify-between text-[9.5px] mb-1">
                                        <label class="font-bold text-[#1A1C1E]">رقم العميل</label>
                                        <span class="text-[8.5px] text-[#73777E]">9 أرقام</span>
                                    </div>
                                    <input id="demoCustPhone" type="text" dir="ltr" value="${escapeHtml(editing?.phone || "")}" placeholder="771 234 567" class="w-full rounded-[10px] bg-[#EEEDF0] border-[#C3C6CE] text-[10.5px] font-mono py-1.5 px-2 text-right" />
                                </div>
                                <div>
                                    <label class="block text-[9.5px] font-bold text-[#1A1C1E] mb-1">سقف الدين (اختياري)</label>
                                    <div class="flex items-center gap-1.5 rounded-[10px] bg-[#EEEDF0] border border-[#C3C6CE] px-2.5 py-1">
                                        <input type="number" placeholder="200000" class="w-full border-0 bg-transparent p-0 text-[10.5px] font-mono focus:ring-0" />
                                        <span class="text-[9.5px] font-bold text-[#43474D]">${CURRENCY}</span>
                                    </div>
                                </div>
                            </div>
                        </div>

                        <!-- 3. زر الحفظ الكحلي الثابت بالأسفل -->
                        <button type="submit" class="shrink-0 py-2.5 rounded-[12px] bg-[#143250] text-white text-xs font-extrabold flex items-center justify-center gap-1.5 cursor-pointer">
                            <span class="material-symbols-outlined text-sm">check_circle</span>
                            <span>حفظ</span>
                        </button>
                    </form>
                </div>
            `;
        }

        if (m.type === "customerDetails") {
            const c = getCustomerById(m.customerId);
            if (!c) return "";
            const ledger = computeCustomerLedger(c.id);
            const meta = getBalanceMeta(ledger.balance);
            return `
                <div class="absolute inset-0 z-30 bg-black/55 p-3 pt-7 flex items-center justify-center">
                    <div class="w-full max-h-full overflow-y-auto rounded-[22px] bg-[#FAF9FC] border border-[#C3C6CE] p-3 flex flex-col gap-2 shadow-2xl">
                        <div class="flex items-center justify-between">
                            <div>
                                <div class="text-xs font-extrabold text-[#001D37]">تفاصيل العميل</div>
                                <div class="text-[9px] text-[#43474D]">بيانات العميل والرصيد الحالي</div>
                            </div>
                            <button type="button" data-demo-close-modal class="w-7 h-7 rounded-full bg-[#EEEDF0] flex items-center justify-center cursor-pointer"><span class="material-symbols-outlined text-sm">close</span></button>
                        </div>

                        <!-- بطاقة الرصيد الملونة الحقيقية من CustomerDetailsControl.xaml -->
                        <div class="rounded-[16px] overflow-hidden flex items-stretch h-[56px]" style="background:${meta.border}">
                            <div class="w-11 text-white flex items-center justify-center shrink-0" style="background:${meta.accent}">
                                <span class="material-symbols-outlined text-lg">account_balance_wallet</span>
                            </div>
                            <div class="flex-1 px-2.5 flex items-center justify-between">
                                <span class="px-2 py-0.5 rounded-full bg-white/20 text-white text-[8.5px] font-bold">${meta.label}</span>
                                <span class="text-[13.5px] font-extrabold text-white">${fmt(ledger.balance)} ${CURRENCY}</span>
                            </div>
                        </div>

                        <div class="text-[9.5px] font-bold text-[#43474D] px-0.5">بيانات العميل</div>

                        <div class="p-2 rounded-xl bg-white border border-[#C3C6CE]">
                            <div class="text-[8.5px] text-[#43474D]">اسم العميل</div>
                            <div class="text-xs font-extrabold text-[#1A1C1E]">${escapeHtml(c.name)}</div>
                        </div>

                        <div class="grid grid-cols-2 gap-1.5">
                            <div class="p-2 rounded-xl bg-white border border-[#C3C6CE]">
                                <div class="text-[8.5px] text-[#43474D]">رقم العميل</div>
                                <div class="text-[10px] font-mono font-bold text-[#1A1C1E]" dir="ltr">${escapeHtml(c.phone)}</div>
                            </div>
                            <div class="p-2 rounded-xl bg-white border border-[#C3C6CE]">
                                <div class="text-[8.5px] text-[#43474D]">سقف الدين</div>
                                <div class="text-[10px] font-extrabold text-[#1A1C1E]">200,000 ${CURRENCY}</div>
                            </div>
                        </div>

                        <div class="px-2.5 py-1.5 rounded-xl bg-white border border-[#C3C6CE] flex items-center justify-between text-[9px]">
                            <span class="font-semibold text-[#1A1C1E]">آخر سداد: ${todayStr()}</span>
                            <span class="font-bold text-[#43474D]">نشط</span>
                        </div>

                        <button type="button" data-demo-contact="اتصال" class="w-full py-2 rounded-[12px] bg-[#001D37] text-white text-[10.5px] font-extrabold flex items-center justify-center gap-1 cursor-pointer">
                            <span class="material-symbols-outlined text-sm">call</span>
                            <span>اتصال</span>
                        </button>

                        <div class="grid grid-cols-2 gap-1.5 text-[9.5px] font-extrabold">
                            <button type="button" data-demo-contact="رسالة واتساب" class="py-2 rounded-[12px] bg-[#006C4C] text-white cursor-pointer">رسالة واتساب</button>
                            <button type="button" data-demo-contact="رسالة SMS" class="py-2 rounded-[12px] bg-[#016875] text-white cursor-pointer">رسالة SMS</button>
                        </div>

                        <div class="grid grid-cols-2 gap-1.5 text-[9.5px] font-extrabold">
                            <button type="button" data-demo-edit-customer="${c.id}" class="py-2 rounded-[12px] bg-[#143250] text-white cursor-pointer">تعديل العميل</button>
                            <button type="button" data-demo-delete-customer="${c.id}" class="py-2 rounded-[12px] bg-[#FFDAD5] text-[#BA1A1A] border border-[#BA1A1A] cursor-pointer">حذف العميل</button>
                        </div>
                    </div>
                </div>
            `;
        }

        if (m.type === "txDetails") {
            const tx = demo.transactions.find((t) => t.id === m.txId);
            if (!tx) return "";
            const c = getCustomerById(tx.customerId);
            const isInv = tx.type === "invoice";
            const bannerBg = isInv ? "#BA1A1A" : "#006C4C";
            const accentBg = isInv ? "#8E1010" : "#004E37";
            const codeText = isInv ? `#INV-${tx.number}` : `#RC-${tx.number}`;
            const hasItems = isInv && tx.isDetailed && Array.isArray(tx.items) && tx.items.length > 0;
            const itemsRows = hasItems
                ? tx.items.map((it) => `
                    <div class="grid grid-cols-12 py-1 px-1.5 text-[8px] text-center border-t border-[#C3C6CE]">
                        <span class="col-span-5 text-right font-bold truncate">${escapeHtml(it.name)}</span>
                        <span class="col-span-2">${it.qty}</span>
                        <span class="col-span-2">${fmt(it.price)}</span>
                        <span class="col-span-3 font-extrabold text-[#BA1A1A]">${fmt(it.qty * it.price)}</span>
                    </div>
                `).join("")
                : "";

            return `
                <div class="absolute inset-0 z-30 bg-black/55 p-3 pt-7 flex items-center justify-center">
                    <div class="w-full max-h-full rounded-[22px] bg-[#FAF9FC] border border-[#C3C6CE] p-3 flex flex-col gap-2 shadow-2xl overflow-hidden">
                        <!-- 1. الرأس (InvoiceDetailsControl / PaymentBondDetailsControl) -->
                        <div class="flex items-center justify-between shrink-0">
                            <div>
                                <div class="text-xs font-extrabold text-[#001D37]">${isInv ? "تفاصيل الفاتورة" : "تفاصيل سند القبض"}</div>
                                <div class="text-[8.5px] text-[#43474D]">${isInv ? (tx.isDetailed ? "فاتورة تفصيلية" : "فاتورة سريعة") : "سند قبض مالي معتمد"}</div>
                            </div>
                            <button type="button" data-demo-close-modal class="w-7 h-7 rounded-full bg-[#EEEDF0] text-[#1A1C1E] flex items-center justify-center cursor-pointer"><span class="material-symbols-outlined text-sm">close</span></button>
                        </div>

                        <!-- 2. محتوى التفاصيل بدون شريط تمرير -->
                        <div class="flex-1 overflow-y-auto flex flex-col gap-2">
                            <!-- بطاقة المبلغ الملونة -->
                            <div class="rounded-[16px] overflow-hidden flex items-stretch h-[56px]" style="background:${bannerBg}">
                                <div class="px-2.5 text-white flex items-center gap-1 shrink-0" style="background:${accentBg}">
                                    <span class="material-symbols-outlined text-base">${isInv ? "receipt_long" : "payments"}</span>
                                    <span class="font-mono text-[9.5px] font-extrabold" dir="ltr">${codeText}</span>
                                </div>
                                <div class="flex-1 px-2.5 flex items-center justify-end">
                                    <span class="text-[13.5px] font-extrabold text-white">${fmt(tx.amount)} ${CURRENCY}</span>
                                </div>
                            </div>

                            <div class="text-[9.5px] font-bold text-[#43474D] px-0.5">${isInv ? "بيانات الفاتورة" : "بيانات السند"}</div>

                            <!-- بطاقة اسم العميل -->
                            <div class="p-2 rounded-[14px] bg-white border border-[#C3C6CE]">
                                <div class="flex items-center gap-1 text-[8.5px] text-[#43474D]">
                                    <span class="material-symbols-outlined text-xs" style="color:${bannerBg}">person</span>
                                    <span>اسم العميل</span>
                                </div>
                                <div class="text-[11.5px] font-extrabold text-[#1A1C1E] mt-0.5">${escapeHtml(c?.name || "")}</div>
                            </div>

                            <!-- بطاقتا التاريخ ورقم العميل جنبًا إلى جنب -->
                            <div class="grid grid-cols-2 gap-1.5">
                                <div class="p-2 rounded-[14px] bg-white border border-[#C3C6CE]">
                                    <div class="flex items-center gap-1 text-[8.5px] text-[#43474D]">
                                        <span class="material-symbols-outlined text-xs">calendar_today</span>
                                        <span>التاريخ</span>
                                    </div>
                                    <div class="text-[10px] font-mono font-bold text-[#1A1C1E] mt-0.5" dir="ltr">${escapeHtml(tx.date)}</div>
                                </div>
                                <div class="p-2 rounded-[14px] bg-white border border-[#C3C6CE]">
                                    <div class="flex items-center gap-1 text-[8.5px] text-[#43474D]">
                                        <span class="material-symbols-outlined text-xs">call</span>
                                        <span>رقم العميل</span>
                                    </div>
                                    <div class="text-[10px] font-mono font-bold text-[#1A1C1E] mt-0.5" dir="ltr">${escapeHtml(c?.phone || "—")}</div>
                                </div>
                            </div>

                            <!-- بطاقة الملاحظات -->
                            <div class="p-2 rounded-[14px] bg-white border border-[#C3C6CE]">
                                <div class="flex items-center gap-1 text-[8.5px] text-[#43474D]">
                                    <span class="material-symbols-outlined text-xs">notes</span>
                                    <span>ملاحظات</span>
                                </div>
                                <div class="text-[10px] text-[#1A1C1E] mt-0.5">${escapeHtml(tx.notes || "لا توجد ملاحظات")}</div>
                            </div>

                            ${hasItems ? `
                                <div class="flex items-center justify-between px-0.5 pt-0.5">
                                    <span class="text-[9.5px] font-bold text-[#43474D]">عناصر الفاتورة</span>
                                    <span class="text-[9px] font-bold text-[#BA1A1A]">${tx.items.length} أصناف</span>
                                </div>
                                <div class="rounded-[14px] bg-white border border-[#C3C6CE] overflow-hidden">
                                    <div class="grid grid-cols-12 bg-[#EEEDF0] py-1 px-1.5 text-[8px] font-bold text-[#43474D] text-center">
                                        <span class="col-span-5 text-right">المنتج</span><span class="col-span-2">الكمية</span><span class="col-span-2">السعر</span><span class="col-span-3">الإجمالي</span>
                                    </div>
                                    ${itemsRows}
                                    <div class="bg-[#FFF1F0] px-2 py-1.5 flex justify-between text-[9.5px] font-extrabold">
                                        <span>الإجمالي الكلي</span><span class="text-[#BA1A1A]">${fmt(tx.amount)} ${CURRENCY}</span>
                                    </div>
                                </div>
                            ` : ""}

                            <!-- زرا واتساب وSMS -->
                            <div class="grid grid-cols-2 gap-1.5 text-[9.5px] font-extrabold">
                                <button type="button" data-demo-contact="رسالة واتساب" class="py-2 rounded-[12px] bg-[#006C4C] text-white cursor-pointer">رسالة واتساب</button>
                                <button type="button" data-demo-contact="رسالة SMS" class="py-2 rounded-[12px] bg-[#016875] text-white cursor-pointer">رسالة SMS</button>
                            </div>

                            <!-- زر الحذف -->
                            <button type="button" data-demo-delete-tx="${tx.id}" class="py-2 rounded-[12px] bg-[#FFDAD5] text-[#BA1A1A] border border-[#BA1A1A] text-[10px] font-extrabold flex items-center justify-center gap-1 cursor-pointer">
                                <span class="material-symbols-outlined text-sm">delete</span>
                                <span>حذف</span>
                            </button>
                        </div>
                    </div>
                </div>
            `;
        }

        if (m.type === "statementPdf") {
            const c = getCustomerById(m.customerId);
            if (!c) return "";
            const ledger = computeCustomerLedger(c.id);
            const txs = demo.transactions.filter((t) => t.customerId === c.id).slice().reverse();
            let running = 0;
            const rowsHtml = txs.map((t) => {
                const isInv = t.type === "invoice";
                running += isInv ? t.amount : -t.amount;
                return `
                    <div class="grid grid-cols-12 py-1 px-1 text-[7.5px] items-center text-center border-t border-[#EEF2F6]">
                        <span class="col-span-3"><span class="px-1 py-0.5 rounded font-mono font-bold ${isInv ? "bg-[#FEE2E2] text-[#BA1A1A]" : "bg-[#DCFCE7] text-[#006C4C]"}" dir="ltr">${isInv ? `#INV-${t.number}` : `#RC-${t.number}`}</span></span>
                        <span class="col-span-3 text-right truncate">${escapeHtml(t.notes || (isInv ? "فاتورة" : "سند"))}</span>
                        <span class="col-span-3 font-bold ${isInv ? "text-[#BA1A1A]" : "text-[#006C4C]"}">${fmt(t.amount)}</span>
                        <span class="col-span-3 font-bold">${fmt(running)}</span>
                    </div>
                `;
            }).join("");

            return `
                <div class="absolute inset-0 z-30 bg-black/60 p-2.5 pt-7 flex items-center justify-center">
                    <div class="w-full max-h-full overflow-y-auto rounded-[18px] bg-white border border-[#DCE2EA] p-2.5 flex flex-col gap-2 shadow-2xl">
                        <div class="flex items-center justify-between pb-1.5 border-b-[1.5px] border-[#001D37]">
                            <div class="leading-tight"><div class="text-[7px] text-[#64748B]">بيانات المنشأة</div><div class="text-[9.5px] font-extrabold text-[#001D37]">${escapeHtml(demo.storeName)}</div></div>
                            <div class="flex items-center gap-1"><span class="text-[9px] font-extrabold text-[#001D37]">أمان الديون</span><img src="assets/app_logo.png" alt="" class="w-6 h-6 rounded-md" /></div>
                        </div>
                        <div class="rounded-lg bg-[#001D37] text-white px-2 py-1 flex items-center justify-between text-[9.5px] font-extrabold">
                            <span>كشف حساب (A4 PDF)</span><span class="font-mono text-[7.5px]" dir="ltr">${todayStr()}</span>
                        </div>
                        <div class="rounded-lg bg-[#F8FAFC] border border-[#DCE2EA] p-1.5 text-[8.5px] flex justify-between">
                            <span>العميل: <strong>${escapeHtml(c.name)}</strong></span>
                            <span class="font-mono" dir="ltr">${escapeHtml(c.phone)}</span>
                        </div>
                        <div class="rounded-lg border border-[#DCE2EA] overflow-hidden">
                            <div class="grid grid-cols-12 bg-[#F1F5F9] text-[#001D37] text-[7.5px] font-extrabold py-1 px-1 text-center">
                                <span class="col-span-3">رقم الحركة</span><span class="col-span-3">البيان</span><span class="col-span-3">المبلغ</span><span class="col-span-3">الرصيد</span>
                            </div>
                            ${rowsHtml || `<div class="p-2 text-center text-[8px] text-[#64748B]">لا توجد حركات</div>`}
                        </div>
                        <div class="rounded-lg bg-[#F8FAFC] border border-[#DCE2EA] p-1.5 text-[8.5px] flex flex-col gap-0.5">
                            <div class="flex justify-between"><span>إجمالي الفواتير</span><strong>${fmt(ledger.totalInvoices)} ${CURRENCY}</strong></div>
                            <div class="flex justify-between"><span>إجمالي السداد</span><strong class="text-[#006C4C]">${fmt(ledger.totalReceipts)} ${CURRENCY}</strong></div>
                            <div class="flex justify-between pt-1 border-t border-[#DCE2EA] font-extrabold"><span>الرصيد المتبقي</span><span class="text-[#BA1A1A]">${fmt(ledger.balance)} ${CURRENCY}</span></div>
                        </div>
                        <button type="button" data-demo-close-modal class="py-1.5 rounded-xl bg-[#001D37] text-white text-[10.5px] font-extrabold cursor-pointer">إغلاق معاينة PDF</button>
                    </div>
                </div>
            `;
        }

        if (m.type === "allDebtsPdf") {
            const enriched = demo.customers.map((c) => ({ ...c, bal: computeCustomerLedger(c.id).balance }));
            const debtors = enriched.filter((c) => c.bal > 0).sort((a, b) => b.bal - a.bal);
            const creditors = enriched.filter((c) => c.bal < 0);
            const totalDebt = debtors.reduce((s, c) => s + c.bal, 0);

            const rows = debtors.map((c, i) => `
                <div class="grid grid-cols-12 py-1 px-1 text-[8px] items-center text-center border-t border-[#EEF2F6]">
                    <span class="col-span-1 font-bold">${i + 1}</span>
                    <span class="col-span-5 text-right font-bold truncate">${escapeHtml(c.name)}</span>
                    <span class="col-span-6 text-left font-extrabold text-[#BA1A1A]">${fmt(c.bal)} ${CURRENCY}</span>
                </div>
            `).join("");

            return `
                <div class="absolute inset-0 z-30 bg-black/60 p-2.5 pt-7 flex items-center justify-center">
                    <div class="w-full max-h-full overflow-y-auto rounded-[18px] bg-white border border-[#DCE2EA] p-2.5 flex flex-col gap-2 shadow-2xl">
                        <div class="flex items-center justify-between pb-1.5 border-b-[1.5px] border-[#001D37]">
                            <div class="leading-tight"><div class="text-[7px] text-[#64748B]">تقرير شامل</div><div class="text-[9.5px] font-extrabold text-[#001D37]">${escapeHtml(demo.storeName)}</div></div>
                            <img src="assets/app_logo.png" alt="" class="w-6 h-6 rounded-md" />
                        </div>
                        <div class="rounded-lg bg-[#001D37] text-white px-2 py-1 text-[9px] font-extrabold">تقرير الديون الشامل — عليهم ديون (${debtors.length})</div>
                        <div class="rounded-lg border border-[#DCE2EA] overflow-hidden">
                            <div class="grid grid-cols-12 bg-[#F1F5F9] text-[#001D37] text-[7.5px] font-extrabold py-1 px-1 text-center">
                                <span class="col-span-1">م</span><span class="col-span-5 text-right">اسم العميل</span><span class="col-span-6 text-left">المستحق عليه</span>
                            </div>
                            ${rows || `<div class="p-2 text-center text-[8px] text-[#64748B]">لا يوجد مدينون حاليًا</div>`}
                        </div>
                        <div class="rounded-lg bg-[#FFDAD5] px-2 py-1.5 flex justify-between text-[9px] font-extrabold text-[#930009]">
                            <span>الإجمالي العام للديون</span><span>${fmt(totalDebt)} ${CURRENCY}</span>
                        </div>
                        <div class="rounded-lg bg-[#DCE1FF] px-2 py-1 text-[8px] font-bold text-[#001551]">
                            + قسم العملاء الذين لهم فلوس: ${creditors.length} عميل
                        </div>
                        <button type="button" data-demo-close-modal class="py-1.5 rounded-xl bg-[#001D37] text-white text-[10.5px] font-extrabold cursor-pointer">إغلاق التقرير</button>
                    </div>
                </div>
            `;
        }

        return "";
    }

    // ========================================================================
    // التصيير الكامل وربط الأحداث
    // ========================================================================
    function renderPhone() {
        const root = document.getElementById("interactivePhoneRoot");
        if (!root) return;

        let bodyHtml = "";
        if (demo.page === "register") bodyHtml = renderRegisterPage();
        else if (demo.page === "clients") bodyHtml = renderClientsPage();
        else if (demo.page === "transactions") bodyHtml = renderTransactionsPage();
        else if (demo.page === "statement") bodyHtml = renderStatementPage();
        else if (demo.page === "settings") bodyHtml = renderSettingsPage();

        const toastHtml = demo.toast
            ? `<div class="absolute bottom-14 left-3 right-3 z-40 px-3 py-2 rounded-xl bg-[#001D37] text-white text-[10px] font-bold text-center shadow-lg">${escapeHtml(demo.toast)}</div>`
            : "";

        root.innerHTML = bodyHtml + renderModal() + toastHtml;
        bindPhoneEvents(root);
    }

    function bindPhoneEvents(root) {
        const clientSearch = root.querySelector("#demoClientSearchInput");
        if (clientSearch) {
            clientSearch.addEventListener("input", (e) => {
                demo.clientSearch = e.target.value;
                renderPhone();
                const ref = document.getElementById("demoClientSearchInput");
                if (ref) { ref.focus(); ref.setSelectionRange(ref.value.length, ref.value.length); }
            });
        }

        const txSearch = root.querySelector("#demoTxSearchInput");
        if (txSearch) {
            txSearch.addEventListener("input", (e) => {
                demo.txSearch = e.target.value;
                renderPhone();
                const ref = document.getElementById("demoTxSearchInput");
                if (ref) { ref.focus(); ref.setSelectionRange(ref.value.length, ref.value.length); }
            });
        }

        const regForm = root.querySelector("#demoRegisterForm");
        if (regForm) {
            regForm.addEventListener("submit", (e) => {
                e.preventDefault();
                demo.storeName = root.querySelector("#demoRegStoreName").value.trim() || demo.storeName;
                demo.storePhone = root.querySelector("#demoRegStorePhone").value.trim() || demo.storePhone;
                navigateToPage("clients");
                showToast(`أهلاً بك في ${demo.storeName}!`);
            });
        }

        const invForm = root.querySelector("#demoInvoiceForm");
        if (invForm) {
            invForm.addEventListener("submit", (e) => {
                e.preventDefault();
                const notes = root.querySelector("#demoInvoiceNotes")?.value.trim() || "";
                let amount = 0;
                if (draftInvoiceDetailed) {
                    amount = draftInvoiceItems.reduce((s, it) => s + (it.qty * it.price), 0);
                    if (amount <= 0) { showToast("أضف صنفاً واحداً على الأقل أولاً"); return; }
                } else {
                    amount = Number(root.querySelector("#demoInvoiceAmount")?.value || 0);
                    if (amount <= 0) return;
                }
                const num = demo.nextInvoiceNum++;
                demo.transactions.unshift({
                    id: `inv-${num}`, type: "invoice", number: num,
                    customerId: demo.modal.customerId, amount, date: todayStr(),
                    notes: notes || (draftInvoiceDetailed ? "فاتورة تفصيلية" : "فاتورة سريعة"),
                    isDetailed: draftInvoiceDetailed, items: draftInvoiceItems.slice()
                });
                demo.modal = null;
                draftInvoiceItems = [];
                showToast(`تم حفظ الفاتورة #INV-${num} وتحديث الرصيد!`);
            });
        }

        const rcForm = root.querySelector("#demoReceiptForm");
        if (rcForm) {
            rcForm.addEventListener("submit", (e) => {
                e.preventDefault();
                const amount = Number(root.querySelector("#demoReceiptAmount")?.value || 0);
                const notes = root.querySelector("#demoReceiptNotes")?.value.trim() || "دفعة نقدية";
                if (amount <= 0) return;
                const num = demo.nextReceiptNum++;
                demo.transactions.unshift({
                    id: `rc-${num}`, type: "receipt", number: num,
                    customerId: demo.modal.customerId, amount, date: todayStr(), notes
                });
                demo.modal = null;
                showToast(`تم حفظ سند القبض #RC-${num} وتوزيعه تلقائياً!`);
            });
        }

        const custForm = root.querySelector("#demoCustomerForm");
        if (custForm) {
            custForm.addEventListener("submit", (e) => {
                e.preventDefault();
                const name = root.querySelector("#demoCustName").value.trim();
                const phone = root.querySelector("#demoCustPhone").value.trim() || "770000000";
                if (!name) return;
                if (demo.modal.customerId) {
                    const c = getCustomerById(demo.modal.customerId);
                    if (c) { c.name = name; c.phone = phone; }
                    demo.modal = null;
                    showToast("تم تحديث بيانات العميل بنجاح!");
                } else {
                    demo.customers.unshift({ id: demo.nextCustomerId++, name, phone, overdueDays: 0 });
                    demo.modal = null;
                    showToast(`تمت إضافة العميل «${name}»!`);
                }
            });
        }
    }

    function setupGlobalDemoClickDelegation() {
        const root = document.getElementById("interactivePhoneRoot");
        if (!root) return;

        root.addEventListener("mouseenter", () => { isInteractingWithPhone = true; });
        root.addEventListener("mouseleave", () => { isInteractingWithPhone = false; });

        root.addEventListener("click", (e) => {
            const target = e.target.closest("[data-demo-nav], [data-demo-filter], [data-demo-open-invoice], [data-demo-open-receipt], [data-demo-open-statement], [data-demo-add-customer], [data-demo-customer-details], [data-demo-edit-customer], [data-demo-delete-customer], [data-demo-tx-details], [data-demo-delete-tx], [data-demo-toggle-unpaid], [data-demo-export-statement-pdf], [data-demo-all-debts-pdf], [data-demo-cloud-sync], [data-demo-local-backup], [data-demo-change-pass], [data-demo-refresh-sub], [data-demo-tpl-tab], [data-demo-save-tpl], [data-demo-reset-tpl], [data-demo-logout], [data-demo-delete-account], [data-demo-toggle-auth], [data-demo-contact], [data-demo-close-modal], [data-demo-inv-mode], [data-demo-add-item], [data-demo-remove-item]");
            if (!target) return;

            if (target.hasAttribute("data-demo-save-tpl")) {
                showToast("تم حفظ قالب الرسالة بنجاح ✓");
                return;
            }
            if (target.hasAttribute("data-demo-reset-tpl")) {
                showToast("تمت استعادة النص الأصلي للقالب ✓");
                return;
            }
            if (target.hasAttribute("data-demo-logout")) {
                isLoginMode = true;
                navigateToPage("register");
                showToast("تم تسجيل الخروج بنجاح");
                return;
            }
            if (target.hasAttribute("data-demo-delete-account")) {
                showToast("في التطبيق الفعلي يطلب تأكيداً قبل حذف الحساب");
                return;
            }

            if (target.hasAttribute("data-demo-toggle-auth")) {
                isLoginMode = !isLoginMode;
                renderPhone();
                return;
            }
            if (target.hasAttribute("data-demo-refresh-sub")) {
                showToast("الاشتراك نشط ومحدّث من الخادم ✓");
                return;
            }
            if (target.hasAttribute("data-demo-tpl-tab")) {
                activeTemplateTab = target.getAttribute("data-demo-tpl-tab");
                renderPhone();
                return;
            }
            if (target.hasAttribute("data-demo-contact")) {
                showToast(`يفتح تطبيق ${target.getAttribute("data-demo-contact")} مباشرة على الجوال ✓`);
                return;
            }

            if (target.hasAttribute("data-demo-nav")) {
                navigateToPage(target.getAttribute("data-demo-nav"));
                return;
            }
            if (target.hasAttribute("data-demo-filter")) {
                demo.clientFilter = target.getAttribute("data-demo-filter");
                renderPhone();
                return;
            }
            if (target.hasAttribute("data-demo-open-invoice")) {
                draftInvoiceDetailed = false;
                draftInvoiceItems = [];
                demo.modal = { type: "invoice", customerId: Number(target.getAttribute("data-demo-open-invoice")) };
                renderPhone();
                return;
            }
            if (target.hasAttribute("data-demo-inv-mode")) {
                draftInvoiceDetailed = target.getAttribute("data-demo-inv-mode") === "detailed";
                renderPhone();
                return;
            }
            if (target.hasAttribute("data-demo-add-item")) {
                const name = root.querySelector("#demoItemName")?.value.trim();
                const qty = Number(root.querySelector("#demoItemQty")?.value || 1);
                const price = Number(root.querySelector("#demoItemPrice")?.value || 0);
                if (!name || price <= 0) { showToast("أدخل اسم الصنف وسعره أولاً"); return; }
                draftInvoiceItems.push({ name, qty: Math.max(1, qty), price });
                renderPhone();
                return;
            }
            if (target.hasAttribute("data-demo-remove-item")) {
                draftInvoiceItems.splice(Number(target.getAttribute("data-demo-remove-item")), 1);
                renderPhone();
                return;
            }
            if (target.hasAttribute("data-demo-open-receipt")) {
                demo.modal = { type: "receipt", customerId: Number(target.getAttribute("data-demo-open-receipt")) };
                renderPhone();
                return;
            }
            if (target.hasAttribute("data-demo-open-statement")) {
                demo.statementCustomerId = Number(target.getAttribute("data-demo-open-statement"));
                demo.statementUnpaidOnly = false;
                navigateToPage("statement");
                return;
            }
            if (target.hasAttribute("data-demo-add-customer")) {
                demo.modal = { type: "customerForm", customerId: null };
                renderPhone();
                return;
            }
            if (target.hasAttribute("data-demo-customer-details")) {
                demo.modal = { type: "customerDetails", customerId: Number(target.getAttribute("data-demo-customer-details")) };
                renderPhone();
                return;
            }
            if (target.hasAttribute("data-demo-edit-customer")) {
                demo.modal = { type: "customerForm", customerId: Number(target.getAttribute("data-demo-edit-customer")) };
                renderPhone();
                return;
            }
            if (target.hasAttribute("data-demo-delete-customer")) {
                const id = Number(target.getAttribute("data-demo-delete-customer"));
                demo.customers = demo.customers.filter((c) => c.id !== id);
                demo.transactions = demo.transactions.filter((t) => t.customerId !== id);
                demo.modal = null;
                showToast("تم حذف العميل وجميع حركاته!");
                return;
            }
            if (target.hasAttribute("data-demo-tx-details")) {
                demo.modal = { type: "txDetails", txId: target.getAttribute("data-demo-tx-details") };
                renderPhone();
                return;
            }
            if (target.hasAttribute("data-demo-delete-tx")) {
                const txId = target.getAttribute("data-demo-delete-tx");
                demo.transactions = demo.transactions.filter((t) => t.id !== txId);
                demo.modal = null;
                showToast("تم حذف الحركة وإعادة حساب الرصيد تلقائياً!");
                return;
            }
            if (target.hasAttribute("data-demo-toggle-unpaid")) {
                demo.statementUnpaidOnly = !demo.statementUnpaidOnly;
                renderPhone();
                return;
            }
            if (target.hasAttribute("data-demo-export-statement-pdf")) {
                demo.modal = { type: "statementPdf", customerId: demo.statementCustomerId };
                renderPhone();
                return;
            }
            if (target.hasAttribute("data-demo-all-debts-pdf")) {
                demo.modal = { type: "allDebtsPdf" };
                renderPhone();
                return;
            }
            if (target.hasAttribute("data-demo-cloud-sync")) {
                showToast("تم رفع نسخة احتياطية سحابية مشفرة بنجاح ✓");
                return;
            }
            if (target.hasAttribute("data-demo-local-backup")) {
                showToast("تم حفظ نسخة قاعدة البيانات المحلية بنجاح ✓");
                return;
            }
            if (target.hasAttribute("data-demo-change-pass")) {
                showToast("نافذة تغيير الرمز السري جاهزة في التطبيق ✓");
                return;
            }
            if (target.hasAttribute("data-demo-close-modal")) {
                demo.modal = null;
                renderPhone();
            }
        });
    }

    function initDemoApp() {
        const root = document.getElementById("interactivePhoneRoot");
        if (!root) return;

        setupGlobalDemoClickDelegation();

        const stepButtons = Array.from(document.querySelectorAll("[data-step-btn]"));
        stepButtons.forEach((btn) => {
            const idx = Number(btn.getAttribute("data-step-btn"));
            if (!STEP_TO_PAGE[idx]) return;
            btn.addEventListener("click", () => navigateToPage(STEP_TO_PAGE[idx]));
        });

        // تفعيل وإغلاق التجربة التفاعلية على الجوال فقط حتى لا يعلق التمرير
        const mobileGate = document.getElementById("demoMobileGate");
        const mobileStartBtn = document.getElementById("demoMobileStartBtn");
        const mobileExitBtn = document.getElementById("demoMobileExitBtn");
        if (mobileGate && mobileStartBtn && mobileExitBtn) {
            mobileStartBtn.addEventListener("click", () => {
                mobileGate.classList.add("is-unlocked");
                mobileExitBtn.classList.remove("hidden");
            });
            mobileExitBtn.addEventListener("click", () => {
                mobileGate.classList.remove("is-unlocked");
                mobileExitBtn.classList.add("hidden");
            });
        }

        const resetBtn = document.getElementById("demoResetBtn");
        if (resetBtn) {
            resetBtn.addEventListener("click", () => {
                demo = INITIAL_STATE();
                navigateToPage("clients");
                showToast("تمت إعادة ضبط البيانات التجريبية ✓");
            });
        }

        navigateToPage("clients");
    }

    document.addEventListener("DOMContentLoaded", initDemoApp);
})();
