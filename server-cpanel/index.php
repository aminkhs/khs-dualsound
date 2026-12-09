<?php
declare(strict_types=1);

require_once __DIR__ . '/db.php';

// Record landing page visit (ignore obvious automated crawlers/bots)
try {
    $ua = (string)($_SERVER['HTTP_USER_AGENT'] ?? '');
    if ($ua !== '' && !preg_match('/bot|crawl|spider|slurp|bingpreview|uptime|curl|wget/i', $ua)) {
        $pdo = khs_db();
        $ipHash = khs_client_ip_hash('visit');
        $ref = khs_clean_param((string)($_SERVER['HTTP_REFERER'] ?? ''), 255);
        $utmSource = khs_clean_param((string)($_GET['utm_source'] ?? ''), 80);
        $utmCampaign = khs_clean_param((string)($_GET['utm_campaign'] ?? ''), 80);
        $now = (int) floor(microtime(true) * 1000);

        $stmt = $pdo->prepare(
            'INSERT INTO page_visits (page_path, ip_hash, referrer, utm_source, utm_campaign, user_agent, created_at)
             VALUES (?, ?, ?, ?, ?, ?, ?)'
        );
        $stmt->execute(['/', $ipHash, $ref, $utmSource, $utmCampaign, khs_clean_param($ua, 240), $now]);
    }
} catch (Throwable $e) {
    // Never break the landing page if analytics DB is busy
}

$winUrl = 'download.php?platform=windows';
$winVersion = htmlspecialchars(WIN_VERSION, ENT_QUOTES, 'UTF-8');
$winSize = htmlspecialchars(WIN_SIZE_MB, ENT_QUOTES, 'UTF-8');
$winSha = htmlspecialchars(WIN_SHA256, ENT_QUOTES, 'UTF-8');
$appTitle = htmlspecialchars(APP_TITLE, ENT_QUOTES, 'UTF-8');
$siteUrl = htmlspecialchars(SITE_URL, ENT_QUOTES, 'UTF-8');
$githubUrl = htmlspecialchars(GITHUB_URL, ENT_QUOTES, 'UTF-8');
?><!doctype html>
<html lang="fa" dir="rtl">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <title><?= $appTitle ?> — پخش همزمان صدا روی دو خروجی در ویندوز</title>
  <meta name="description" content="اپلیکیشن رایگان و متن‌باز KHS DualSound برای پخش همزمان صدای ویندوز روی دو هدفون یا اسپیکر (سیمی + بلوتوث، دو بلوتوث ۵+، USB) با تنظیم ولوم مستقل و همگام‌سازی تأخیر.">
  <link rel="canonical" href="<?= $siteUrl ?>/">
  <meta property="og:type" content="website">
  <meta property="og:url" content="<?= $siteUrl ?>/">
  <meta property="og:title" content="<?= $appTitle ?> — پخش همزمان صدا روی دو خروجی">
  <meta property="og:description" content="صدای ویندوز را بدون پیچیدگی همزمان به دو خروجی بفرستید و اکو را با اسلایدر تأخیر (0–500ms) به صفر برسانید.">
  <meta property="og:image" content="<?= $siteUrl ?>/assets/app-icon.png">
  <meta name="twitter:card" content="summary">
  <link rel="icon" type="image/png" href="assets/app-icon.png">
  <link rel="stylesheet" href="assets/landing.css">
</head>
<body>
  <header class="site-header">
    <div class="khs-container nav-row">
      <a href="./" class="brand-lockup">
        <img src="assets/app-icon.png" alt="<?= $appTitle ?>" class="app-icon-sm">
        <div>
          <span class="brand-name">khs.dualsound</span>
          <span class="brand-sub">صدای دوگانه برای ویندوز ۱۰ و ۱۱</span>
        </div>
      </a>

      <nav class="nav-links" aria-label="ناوبری صفحه">
        <a href="#features">امکانات</a>
        <a href="#quickstart">شروع سریع</a>
        <a href="#modes">حالت‌های پخش</a>
        <a href="#faq">سوالات متداول</a>
      </nav>

      <div class="nav-actions">
        <button type="button" id="theme-toggle" class="khs-btn khs-btn--icon" aria-label="تغییر تم روشن و تاریک" title="تغییر تم">◐</button>
        <a href="<?= $githubUrl ?>" target="_blank" rel="noopener noreferrer" class="khs-btn khs-btn--outline" data-khs-track="github_click" data-khs-label="header">گیت‌هاب</a>
        <a href="<?= $winUrl ?>" download class="khs-btn khs-btn--primary" data-khs-track="download_click" data-khs-label="header">دانلود ویندوز</a>
      </div>
    </div>
  </header>

  <main class="khs-container">
    <!-- KHS Lime Hero -->
    <section class="hero">
      <div>
        <div class="hero-pills">
          <span class="pill-ink">OPEN SOURCE • MIT</span>
          <span class="pill-soft">نسخه <span class="latin-inline">v<?= $winVersion ?></span> • رایگان</span>
          <span class="live-badge" id="live-downloads-pill" hidden>
            <span data-khs-downloads>۰</span> دانلود
          </span>
        </div>

        <h1 class="hero-title">
          یک صدای ویندوز؛<br>
          همزمان روی دو خروجی.
        </h1>

        <p class="hero-lead">
          دو هدفون سیمی و بلوتوث، دو هدفون بلوتوث ۵+ یا اسپیکر و هدفون را همزمان به یک سیستم وصل کنید.
          با رابط ساده <strong>KHS DualSound</strong>، ولوم و تأخیر هر خروجی را مستقل تنظیم کنید و بدون شلوغی میکسرهای قدیمی فیلم ببینید یا بازی کنید.
        </p>

        <div class="hero-cta">
          <a href="<?= $winUrl ?>" download class="khs-btn khs-btn--dark khs-btn--lg" data-khs-track="download_click" data-khs-label="hero_primary">
            <span>دانلود نسخه پورتابل ویندوز</span>
            <span aria-hidden="true">↓</span>
          </a>
          <a href="<?= $githubUrl ?>" target="_blank" rel="noopener noreferrer" class="khs-btn khs-btn--hero-outline khs-btn--lg" data-khs-track="github_click" data-khs-label="hero_source">
            <span>سورس‌کد در GitHub</span>
            <span aria-hidden="true">↗</span>
          </a>
        </div>

        <div class="hero-meta">
          <span>ویندوز ۱۰ و ۱۱ (<span class="latin-inline">64-bit</span>)</span>
          <span>•</span>
          <span>حجم <strong class="latin-inline"><?= $winSize ?></strong> (بدون نیاز به نصب دات‌نت)</span>
          <span>•</span>
          <span>کارکرد فوری بدون درایور اضافه</span>
        </div>
      </div>

      <!-- Visual Desktop App Preview Mockup -->
      <div class="app-mockup" aria-hidden="true">
        <div class="mock-topbar">
          <span class="mock-brand-chip">khs.</span>
          <span class="pill-soft" style="font-size:11px;padding:4px 10px">هاب مجازی • 48 kHz</span>
        </div>

        <div class="mock-dark-hero">
          <div>
            <span class="mock-status">● پخش دوگانه فعال</span>
            <div style="font-size:13px;font-weight:700;margin-top:6px">همگام‌سازی زنده دو خروجی</div>
          </div>
          <span class="mock-lime-cta">توقف پخش</span>
        </div>

        <div class="mock-outputs">
          <div class="mock-card">
            <span class="mock-tag mock-tag--mint">خروجی اول (A)</span>
            <div class="mock-dev-name">Headphones (Realtek)</div>
            <div class="mock-bar-bg"><div class="mock-bar-fill" style="width:78%"></div></div>
            <div style="display:flex;justify-content:space-between;font-size:11px">
              <span>تأخیر هدفون سیمی</span>
              <strong class="latin-inline">150 ms</strong>
            </div>
          </div>

          <div class="mock-card">
            <span class="mock-tag mock-tag--sky">خروجی دوم (B)</span>
            <div class="mock-dev-name">JBL Tour Pro 2 (BT)</div>
            <div class="mock-bar-bg"><div class="mock-bar-fill" style="width:74%"></div></div>
            <div style="display:flex;justify-content:space-between;font-size:11px">
              <span>ولوم خروجی</span>
              <strong class="latin-inline">100%</strong>
            </div>
          </div>
        </div>
      </div>
    </section>

    <!-- Pastel Category Features -->
    <section id="features" class="section">
      <div class="section-header">
        <span class="section-kicker">طراحی‌شده برای سادگی و دقت</span>
        <h2 class="section-title">جایگزین سبک و مدرن برای ابزارهای پیچیده</h2>
        <p class="section-sub">به جای کلنجار رفتن با سیم‌کشی‌های گیج‌کننده صوتی، فقط دو خروجی را انتخاب کنید و پخش را بزنید.</p>
      </div>

      <div class="cards-3">
        <article class="khs-card khs-card--mint">
          <div class="card-icon-badge">⇄</div>
          <h3>دو حالت کاری هوشمند</h3>
          <p>در حالت <strong>آینه‌ای (Loopback)</strong> بدون نصب هیچ درایوری بلافاصله کار می‌کند، و با <strong>هاب مجازی (VB-Cable)</strong> کنترل کاملاً مستقل روی هر دو خروجی و بازگردانی خودکار صدای ویندوز می‌دهد.</p>
        </article>

        <article class="khs-card khs-card--sky">
          <div class="card-icon-badge">⏱</div>
          <h3>تنظیم تأخیر بدون اکو</h3>
          <p>برای هر خروجی اسلایدر تأخیر <span class="latin-inline">0–500 ms</span> (با پریست آماده بلوتوث <span class="latin-inline">+150 ms</span>) و دکمه <strong>تست همگام‌سازی <span class="latin-inline">1 kHz</span></strong> دارد تا صدای سیمی و بلوتوث کاملاً هم‌زمان شوند.</p>
        </article>

        <article class="khs-card khs-card--butter">
          <div class="card-icon-badge">∿</div>
          <h3>تبدیل نرخ نمونه و جبران کلاک</h3>
          <p>موتور <span class="latin-inline">WASAPI</span> با درون‌یابی <span class="latin-inline">Hermite</span> تفاوت <span class="latin-inline">44.1 kHz</span> و <span class="latin-inline">48 kHz</span> را خودکار تبدیل می‌کند و انحراف ساعت دو سخت‌افزار را در پخش طولانی بدون تق‌تق جبران می‌کند.</p>
        </article>
      </div>
    </section>

    <!-- Quick Start -->
    <section id="quickstart" class="section">
      <div class="section-header">
        <span class="section-kicker">شروع سریع</span>
        <h2 class="section-title">در ۳۰ ثانیه دو هدفون را همزمان کنید</h2>
      </div>

      <div class="cards-3">
        <article class="khs-card">
          <span class="step-num">1</span>
          <h3>دانلود و اجرا</h3>
          <p>فایل زیپ پورتابل را استخراج کرده و <span class="latin-inline">KhsDualSound.exe</span> را اجرا کنید. تمام پیش‌نیازها داخل بسته قرار دارد.</p>
        </article>

        <article class="khs-card">
          <span class="step-num">2</span>
          <h3>انتخاب دو خروجی</h3>
          <p>خروجی اول (مثلاً هدفون سیمی یا اسپیکر) و خروجی دوم (مثلاً هدفون بلوتوث یا USB) را از لیست انتخاب کنید.</p>
        </article>

        <article class="khs-card">
          <span class="step-num">3</span>
          <h3>پخش و همگام‌سازی</h3>
          <p>دکمه «شروع پخش دوگانه» را بزنید و با <span class="latin-inline">Ctrl+Alt+D</span> یا آیکون کنار ساعت کنترل سریع داشته باشید.</p>
        </article>
      </div>
    </section>

    <!-- Featured Dark Architecture Section -->
    <section id="modes" class="section dark-feature-section">
      <div class="section-header" style="margin-bottom:0">
        <span class="section-kicker">معماری صوتی ویندوز</span>
        <h2 class="section-title" style="color:#FFFFFF">مقایسه دو حالت مسیریابی صدا</h2>
        <p class="section-sub">در هر لحظه با یک کلیک بین حالت آماده به کار و حالت حرفه‌ای جابجا شوید.</p>
      </div>

      <div class="cards-2">
        <article class="dark-mode-card">
          <span class="mock-tag mock-tag--sky">آماده به کار بدون درایور</span>
          <h3>حالت آینه‌ای (<span class="latin-inline">WASAPI Loopback</span>)</h3>
          <ul>
            <li>بدون نیاز به نصب هیچ درایور مجازی؛ بلافاصله پس از اجرا آماده است.</li>
            <li>صدای خروجی اول را زنده کپچر کرده و همزمان به خروجی دوم می‌فرستد.</li>
            <li>تنظیم ولوم مستقل و اسلایدر تأخیر <span class="latin-inline">0–500 ms</span> روی خروجی دوم فعال است.</li>
            <li>مناسب برای شروع سریع روی هر سیستم ویندوز ۱۰ یا ۱۱.</li>
          </ul>
        </article>

        <article class="dark-mode-card">
          <span class="mock-tag mock-tag--mint">حالت حرفه‌ای (با VB-Cable)</span>
          <h3>حالت هاب مجازی (<span class="latin-inline">Virtual Hub</span>)</h3>
          <ul>
            <li>تشخیص خودکار درایور مجازی امضاشده (مثل <span class="latin-inline">VB-Cable</span>).</li>
            <li>تغییر خودکار خروجی پیش‌فرض هنگام شروع و <strong>بازگردانی تضمینی</strong> هنگام خروج یا حتی بعد از کرش.</li>
            <li>ولوم نرم‌افزاری مستقل تا <span class="latin-inline">120%</span> با Soft Limiter، Mute مجزا و Delay مستقل برای هر دو خروجی.</li>
            <li>حفظ پخش خروجی دیگر و اتصال مجدد خودکار (<span class="latin-inline">Auto-Reconnect</span>) هنگام قطع و وصل هدفون بلوتوث.</li>
          </ul>
        </article>
      </div>
    </section>

    <!-- FAQ -->
    <section id="faq" class="section">
      <div class="section-header">
        <span class="section-kicker">سوالات متداول</span>
        <h2 class="section-title">پاسخ به پرسش‌های رایج</h2>
      </div>

      <div class="faq-list">
        <details class="faq-item">
          <summary>آیا با دو هدفون بلوتوث همزمان کار می‌کند؟</summary>
          <p class="faq-answer">بله، به شرطی که کارت بلوتوث سیستم (معمولاً بلوتوث ۵ به بالا با LE Audio یا دو آداپتور/دانگل مجزا) اجازه دهد ویندوز هر دو هدفون را همزمان به عنوان دو دستگاه فعال در لیست Playback بشناسد. به محض دیده شدن در لیست ویندوز، KHS DualSound صدا را همزمان به هر دو می‌فرستد.</p>
        </details>

        <details class="faq-item">
          <summary>چرا هنگام پخش همزمان روی هدفون سیمی و بلوتوث صدا اکو دارد؟</summary>
          <p class="faq-answer">هدفون بلوتوث به صورت طبیعی حدود ۱۰۰ تا ۲۰۰ میلی‌ثانیه تأخیر دارد در حالی که هدفون سیمی تقریباً بدون تأخیر است. کافی است روی کارت خروجی سیمی، پریست «بلوتوث (+150ms)» را بزنید و با دکمه «تست همگام‌سازی» مقدار را دقیقاً مطابق گوش خود تنظیم کنید تا اکو کاملاً از بین برود.</p>
        </details>

        <details class="faq-item">
          <summary>آیا برای اجرای برنامه نیاز به نصب .NET یا ابزار دیگری هست؟</summary>
          <p class="faq-answer">خیر؛ نسخه پورتابل به صورت Self-Contained برای <span class="latin-inline">win-x64</span> منتشر شده و فقط از <span class="latin-inline">WebView2</span> بومی ویندوز ۱۰/۱۱ استفاده می‌کند.</p>
        </details>

        <details class="faq-item">
          <summary>آیا اطلاعات یا صدای من به سرور ارسال می‌شود؟</summary>
          <p class="faq-answer">ابداً. تمام پردازش صدا به صورت کاملاً محلی روی ویندوز انجام می‌شود و سورس‌کد کامل اپلیکیشن با مجوز MIT روی گیت‌هاب منتشر شده است.</p>
        </details>
      </div>
    </section>

    <!-- Final CTA -->
    <section class="section">
      <div class="final-cta-card">
        <div>
          <h2 class="section-title" style="margin-bottom:6px">آماده پخش دوگانه هستید؟</h2>
          <p class="section-sub">نسخه پورتابل ویندوز را دانلود کنید یا کد منبع را در گیت‌هاب ببینید.</p>
        </div>
        <div class="hero-cta" style="margin-bottom:0">
          <a href="<?= $winUrl ?>" download class="khs-btn khs-btn--primary khs-btn--lg" data-khs-track="download_click" data-khs-label="footer_cta">
            <span>دانلود ویندوز (v<?= $winVersion ?>)</span>
            <span aria-hidden="true">↓</span>
          </a>
          <a href="<?= $githubUrl ?>" target="_blank" rel="noopener noreferrer" class="khs-btn khs-btn--outline khs-btn--lg" data-khs-track="github_click" data-khs-label="footer_github">
            <span>مشاهده در GitHub</span>
          </a>
        </div>
      </div>

      <div class="checksum-bar">
        <div>
          <strong>SHA-256:</strong>
          <span class="checksum-code"><?= $winSha ?></span>
        </div>
        <button type="button" id="copy-sha256" class="khs-btn khs-btn--outline" style="min-height:40px;padding:6px 14px;font-size:13px" data-sha256="<?= $winSha ?>">کپی هش</button>
      </div>
    </section>
  </main>

  <footer class="site-footer">
    <div class="khs-container footer-row">
      <div>© 2026 KHS DualSound — طراحی‌شده با <span class="latin-inline">KHS Design System</span></div>
      <div class="footer-links">
        <a href="https://aminkhs.com" target="_blank" rel="noopener noreferrer">aminkhs.com</a>
        <a href="<?= $githubUrl ?>" target="_blank" rel="noopener noreferrer">GitHub</a>
        <a href="stats.php" target="_blank" rel="noopener noreferrer">آمار JSON</a>
      </div>
    </div>
  </footer>

  <script src="assets/tracker.js" defer></script>
</body>
</html>
