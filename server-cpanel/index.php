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

$apkUrl = 'download.php?platform=android';
$apkVersion = htmlspecialchars(APK_VERSION, ENT_QUOTES, 'UTF-8');
$apkSize = htmlspecialchars(APK_SIZE_MB, ENT_QUOTES, 'UTF-8');
$apkSha = htmlspecialchars(APK_SHA256, ENT_QUOTES, 'UTF-8');

$appTitle = htmlspecialchars(APP_TITLE, ENT_QUOTES, 'UTF-8');
$siteUrl = htmlspecialchars(SITE_URL, ENT_QUOTES, 'UTF-8');
$githubUrl = htmlspecialchars(GITHUB_URL, ENT_QUOTES, 'UTF-8');
?><!doctype html>
<html lang="fa" dir="rtl">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <title><?= $appTitle ?> — پخش همزمان صدا در ویندوز و اندروید</title>
  <meta name="description" content="اپلیکیشن رایگان و متن‌باز KHS DualSound برای ویندوز و اندروید: پخش همزمان روی دو خروجی در ویندوز به همراه رادار همگام‌سازی آهنگ و صدای زنده بین اندروید و ویندوز روی وای‌فای/هات‌اسپات و بلوتوث.">
  <link rel="canonical" href="<?= $siteUrl ?>/">
  <meta property="og:type" content="website">
  <meta property="og:url" content="<?= $siteUrl ?>/">
  <meta property="og:title" content="<?= $appTitle ?> — پخش همزمان صدا در ویندوز و اندروید">
  <meta property="og:description" content="صدای ویندوز را به دو خروجی بفرستید و با رادار وای‌فای/بلوتوث، گوشی‌های اندرویدی و کامپیوترها را کاملاً همگام کنید.">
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
          <span class="brand-sub">ویندوز ۱۰/۱۱ و اندروید ۸+</span>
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
        <a href="<?= $apkUrl ?>" download class="khs-btn khs-btn--outline" data-khs-track="download_click" data-khs-label="header_android">دانلود اندروید</a>
        <a href="<?= $winUrl ?>" download class="khs-btn khs-btn--primary" data-khs-track="download_click" data-khs-label="header_windows">دانلود ویندوز</a>
      </div>
    </div>
  </header>

  <main class="khs-container">
    <!-- KHS Lime Hero -->
    <section class="hero">
      <div>
        <div class="hero-pills">
          <span class="pill-ink">WINDOWS × ANDROID</span>
          <span class="pill-soft">نسخه <span class="latin-inline">v<?= $winVersion ?></span> • رایگان و متن‌باز</span>
          <span class="live-badge" id="live-downloads-pill" hidden>
            <span data-khs-downloads>۰</span> دانلود
          </span>
        </div>

        <h1 class="hero-title">
          یک صدا؛ همزمان روی<br>
          گوشی‌ها، هدفون‌ها و ویندوز.
        </h1>

        <p class="hero-lead">
          در ویندوز صدا را همزمان به دو خروجی (سیمی + بلوتوث یا اسپیکر + هدفون) بفرستید و با
          <strong>رادار همگام‌سازی</strong> روی وای‌فای/هات‌اسپات یا بلوتوث، گوشی‌های اندرویدی و کامپیوترها را به یک مهمانی صوتی کاملاً سینک وصل کنید.
        </p>

        <div class="hero-cta">
          <a href="<?= $winUrl ?>" download class="khs-btn khs-btn--dark khs-btn--lg" data-khs-track="download_click" data-khs-label="hero_windows">
            <span>دانلود ویندوز (v<?= $winVersion ?>)</span>
            <span aria-hidden="true">↓</span>
          </a>
          <a href="<?= $apkUrl ?>" download class="khs-btn khs-btn--dark khs-btn--lg" data-khs-track="download_click" data-khs-label="hero_android">
            <span>دانلود اندروید APK (v<?= $apkVersion ?>)</span>
            <span aria-hidden="true">↓</span>
          </a>
          <a href="<?= $githubUrl ?>" target="_blank" rel="noopener noreferrer" class="khs-btn khs-btn--hero-outline khs-btn--lg" data-khs-track="github_click" data-khs-label="hero_source">
            <span>GitHub</span>
            <span aria-hidden="true">↗</span>
          </a>
        </div>

        <div class="hero-meta">
          <span>ویندوز پورتابل (<strong class="latin-inline"><?= $winSize ?></strong>)</span>
          <span>•</span>
          <span>اندروید ۸+ (<strong class="latin-inline"><?= $apkSize ?></strong>)</span>
          <span>•</span>
          <span>پشتیبانی از وای‌فای، هات‌اسپات و بلوتوث</span>
        </div>
      </div>

      <!-- Visual Desktop + Radar Preview Mockup -->
      <div class="app-mockup" aria-hidden="true">
        <div class="mock-topbar">
          <span class="mock-brand-chip">khs.</span>
          <span class="pill-soft" style="font-size:11px;padding:4px 10px">رادار وای‌فای / هات‌اسپات</span>
        </div>

        <div class="mock-dark-hero">
          <div>
            <span class="mock-status">● همگام‌سازی فعال (12 ms)</span>
            <div style="font-size:13px;font-weight:700;margin-top:6px">موج لیمویی ↔ آوای آبی</div>
          </div>
          <span class="mock-lime-cta">پخش همزمان</span>
        </div>

        <div class="mock-outputs">
          <div class="mock-card">
            <span class="mock-tag mock-tag--mint">خروجی ویندوز (A)</span>
            <div class="mock-dev-name">Speakers / Wired Headphones</div>
            <div class="mock-bar-bg"><div class="mock-bar-fill" style="width:82%"></div></div>
            <div style="display:flex;justify-content:space-between;font-size:11px">
              <span>تأخیر هدفون سیمی</span>
              <strong class="latin-inline">150 ms</strong>
            </div>
          </div>

          <div class="mock-card">
            <span class="mock-tag mock-tag--sky">اندروید مهمان (B)</span>
            <div class="mock-dev-name">Pixel / Galaxy (Wi-Fi Sync)</div>
            <div class="mock-bar-bg"><div class="mock-bar-fill" style="width:76%"></div></div>
            <div style="display:flex;justify-content:space-between;font-size:11px">
              <span>تنظیم دقیق</span>
              <strong class="latin-inline">0 ms</strong>
            </div>
          </div>
        </div>
      </div>
    </section>

    <!-- Pastel Category Features -->
    <section id="features" class="section">
      <div class="section-header">
        <span class="section-kicker">طراحی‌شده برای سادگی و دقت</span>
        <h2 class="section-title">یکپارچگی کامل بین ویندوز و اندروید</h2>
        <p class="section-sub">بدون نیاز به اینترنت یا حساب کاربری؛ دستگاه‌ها به صورت خودکار همدیگر را پیدا می‌کنند.</p>
      </div>

      <div class="cards-3">
        <article class="khs-card khs-card--mint">
          <div class="card-icon-badge">◎</div>
          <h3>رادار شبیه SHAREit + نام دلخواه</h3>
          <p>در فضای راداری زنده، همه گوشی‌ها و کامپیوترهای اطراف نمایش داده می‌شوند. هر دستگاه یک نام خودکار فارسی دارد که مستقیماً با دکمه <strong>«تغییر نام»</strong> قابل ویرایش است.</p>
        </article>

        <article class="khs-card khs-card--sky">
          <div class="card-icon-badge">⏱</div>
          <h3>همگام‌سازی دقیق با Clock Sync</h3>
          <p>با پروتکل کلاک <span class="latin-inline">NTP</span> و اسلایدر ریزتنظیم <span class="latin-inline">-250..+250 ms</span>، آهنگ یا صدای زنده روی ویندوز و اندروید دقیقاً هم‌زمان و بدون اکو پخش می‌شود.</p>
        </article>

        <article class="khs-card khs-card--butter">
          <div class="card-icon-badge">⇄</div>
          <h3>پخش دو خروجی محلی در ویندوز</h3>
          <p>در ویندوز ۱۰/۱۱ صدای سیستم را همزمان به دو هدفون/اسپیکر بفرستید، تفاوت <span class="latin-inline">44.1 / 48 kHz</span> را خودکار تبدیل کنید و ولوم هر کدام را مستقل کنترل کنید.</p>
        </article>
      </div>
    </section>

    <!-- Quick Start -->
    <section id="quickstart" class="section">
      <div class="section-header">
        <span class="section-kicker">شروع سریع</span>
        <h2 class="section-title">در ۳۰ ثانیه دستگاه‌ها را به هم وصل کنید</h2>
      </div>

      <div class="cards-3">
        <article class="khs-card">
          <span class="step-num">1</span>
          <h3>نصب روی اندروید یا اجرا در ویندوز</h3>
          <p>روی گوشی فایل APK را نصب کنید و روی لپ‌تاپ فایل پورتابل <span class="latin-inline">KhsDualSound.exe</span> را باز کنید.</p>
        </article>

        <article class="khs-card">
          <span class="step-num">2</span>
          <h3>اتصال روی وای‌فای / هات‌اسپات (یا بلوتوث)</h3>
          <p>دستگاه‌ها به یک وای‌فای یا هات‌اسپات یک گوشی وصل باشند (حالت پیش‌فرض و سریع‌تر) یا روی بلوتوث سوییچ کنید.</p>
        </article>

        <article class="khs-card">
          <span class="step-num">3</span>
          <h3>انتخاب آهنگ و پخش همزمان</h3>
          <p>یک دستگاه «میزبانی» را می‌زند و بقیه با لمس نام میزبان در رادار، با یک کلیک همزمان موزیک یا صدای زنده را پخش می‌کنند.</p>
        </article>
      </div>
    </section>

    <!-- Featured Dark Architecture Section -->
    <section id="modes" class="section dark-feature-section">
      <div class="section-header" style="margin-bottom:0">
        <span class="section-kicker">امکانات ارتباطی</span>
        <h2 class="section-title" style="color:#FFFFFF">حالت‌های همگام‌سازی بین دستگاه‌ها</h2>
        <p class="section-sub">اندروید ↔ اندروید، ویندوز → اندروید و اندروید → ویندوز.</p>
      </div>

      <div class="cards-2">
        <article class="dark-mode-card">
          <span class="mock-tag mock-tag--mint">پیشنهادی (سریع و بدون لگ)</span>
          <h3>وای‌فای / هات‌اسپات (<span class="latin-inline">UDP + HTTP + NTP</span>)</h3>
          <ul>
            <li>کشف خودکار دستگاه‌ها در رادار روی وای‌فای یا هات‌اسپات بدون اینترنت.</li>
            <li>انتقال سریع فایل آهنگ و شروع دقیق در یک میلی‌ثانیه مشترک.</li>
            <li>استریم کم‌تأخیر <span class="latin-inline">48 kHz</span> صدای زنده سیستم ویندوز یا اندروید ۱۰+.</li>
            <li>پشتیبانی همزمان از چند گوشی و کامپیوتر در کنار هم.</li>
          </ul>
        </article>

        <article class="dark-mode-card">
          <span class="mock-tag mock-tag--sky">برای زمانی که وای‌فای نیست</span>
          <h3>بلوتوث مستقیم (<span class="latin-inline">RFCOMM SPP</span>)</h3>
          <ul>
            <li>انتقال فایل آهنگ و فرمان‌های همگام‌سازی مستقیم روی بلوتوث جفت‌شده.</li>
            <li>سوییچ با یک دکمه در بالای صفحه بدون نیاز به تنظیمات پیچیده.</li>
            <li>مناسب برای پخش آهنگ همزمان بین دو دستگاه در سفر یا بیرون.</li>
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
          <summary>آیا برای همگام‌سازی بین دو گوشی یا گوشی و لپ‌تاپ به اینترنت نیاز است؟</summary>
          <p class="faq-answer">خیر. کافی است هات‌اسپات یکی از گوشی‌ها را روشن کنید (حتی با دیتای موبایل خاموش) یا به یک وای‌فای مشترک وصل باشید. بدون وای‌فای هم حالت بلوتوث برای پخش آهنگ همزمان در دسترس است.</p>
        </details>

        <details class="faq-item">
          <summary>چرا حالت وای‌فای / هات‌اسپات پیش‌فرض است؟</summary>
          <p class="faq-answer">پهنای باند وای‌فای ده‌ها برابر بلوتوث است و پینگ بسیار پایینی (~۵ تا ۱۵ میلی‌ثانیه) دارد؛ علاوه بر این، اگر گوشی یا لپ‌تاپ همزمان به هدفون بلوتوث وصل باشد، تداخلی با هدفون ایجاد نمی‌کند.</p>
        </details>

        <details class="faq-item">
          <summary>چطور می‌توانم اختلاف تأخیر اسپیکرها یا هدفون‌ها را دقیق تنظیم کنم؟</summary>
          <p class="faq-answer">در دستگاه گیرنده، اسلایدر «ریزتنظیم همگام‌سازی» (<span class="latin-inline">-250ms</span> تا <span class="latin-inline">+250ms</span>) قرار دارد و میزبان هم دکمه «تست بوق همگام‌سازی» دارد تا با گوش اکو را به صفر برسانید.</p>
        </details>

        <details class="faq-item">
          <summary>آیا سورس‌کد هر دو نسخه ویندوز و اندروید باز است؟</summary>
          <p class="faq-answer">بله، تمام کدهای ویندوز (.NET 8 + React) و اندروید (Kotlin + Jetpack Compose) با مجوز MIT در گیت‌هاب منتشر شده است.</p>
        </details>
      </div>
    </section>

    <!-- Final CTA -->
    <section class="section">
      <div class="final-cta-card">
        <div>
          <h2 class="section-title" style="margin-bottom:6px">آماده پخش همزمان هستید؟</h2>
          <p class="section-sub">نسخه ویندوز و اندروید را دانلود کنید و با یک لمس دستگاه‌ها را همگام کنید.</p>
        </div>
        <div class="hero-cta" style="margin-bottom:0">
          <a href="<?= $winUrl ?>" download class="khs-btn khs-btn--primary khs-btn--lg" data-khs-track="download_click" data-khs-label="footer_windows">
            <span>دانلود ویندوز (v<?= $winVersion ?>)</span>
            <span aria-hidden="true">↓</span>
          </a>
          <a href="<?= $apkUrl ?>" download class="khs-btn khs-btn--dark khs-btn--lg" data-khs-track="download_click" data-khs-label="footer_android">
            <span>دانلود اندروید APK</span>
            <span aria-hidden="true">↓</span>
          </a>
        </div>
      </div>

      <div class="checksum-bar">
        <div>
          <strong>Windows SHA-256:</strong>
          <span class="checksum-code"><?= $winSha ?></span>
        </div>
        <button type="button" id="copy-sha256" class="khs-btn khs-btn--outline" style="min-height:40px;padding:6px 14px;font-size:13px" data-sha256="<?= $winSha ?>">کپی هش</button>
      </div>
      <div class="checksum-bar" style="margin-top:8px">
        <div>
          <strong>Android APK SHA-256:</strong>
          <span class="checksum-code"><?= $apkSha ?></span>
        </div>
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
