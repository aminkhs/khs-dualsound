# راهنمای نصب `dualsound.aminkhs.com` روی cPanel و اتصال به وردپرس

این پوشه (`server-cpanel`) شامل صفحه لندینگ، سیستم شمارش و ردیابی دانلود/بازدید (SQLite) و فایل پورتابل ویندوزی **KHS DualSound** است.

---

## ۱. راه‌اندازی روی cPanel (کمتر از ۳ دقیقه)

1. در cPanel ساب‌دامین **`dualsound.aminkhs.com`** را بسازید و **AutoSSL (HTTPS)** را برای آن فعال کنید.
2. در بخش **MultiPHP Manager** مطمئن شوید نسخه PHP ساب‌دامین روی **PHP 8.1 یا بالاتر** (همراه با افزونه `pdo_sqlite`) قرار دارد.
3. فایل زیپ `dualsound-aminkhs-cpanel.zip` را داخل پوشه روت `dualsound.aminkhs.com` آپلود و **Extract** کنید (سپس فایل `.zip` آپلودشده را پاک کنید تا فضای اضافه نگیرد).
4. آدرس‌های زیر را در مرورگر تست کنید:
   - `https://dualsound.aminkhs.com/` ← صفحه لندینگ و دانلود مستقیم
   - `https://dualsound.aminkhs.com/download/windows` ← لینک مستقیم دانلود با ثبت آمار
   - `https://dualsound.aminkhs.com/api/health` ← تست سلامت سرور (`"ok": true`)
   - `https://dualsound.aminkhs.com/api/stats` ← خروجی JSON آمار زنده برای وردپرس

---

## ۲. اتصال به سایت وردپرس (`aminkhs.com`) برای نمایش آمار

برای اینکه در سایت وردپرسی `aminkhs.com` پروژه **KHS DualSound** و تعداد دانلودهایش را هایلایت کنید، دو روش آماده دارید:

1. **خواندن مستقیم آمار از API (`GET https://dualsound.aminkhs.com/api/stats`):**
   خروجی JSON استاندارد شامل اطلاعات پروژه، تعداد کل دانلودها، دانلود ۲۴ ساعت / ۷ روز / ۳۰ روز اخیر، بازدیدها، و آمار روزانه ۱۴ روز گذشته است:
   ```json
   {
     "ok": true,
     "project": {
       "slug": "khs-dualsound",
       "title": "KHS DualSound",
       "version": "1.0.0",
       "download_url": "https://dualsound.aminkhs.com/download/windows"
     },
     "totals": {
       "downloads": 124,
       "downloads_24h": 14,
       "downloads_7d": 58,
       "visits": 410,
       "unique_visitors": 312
     }
   }
   ```
2. **ارسال لحظه‌ای رویداد دانلود (اختیاری):**
   اگر در وردپرس یک Endpoint ساختید، کافی است آدرس آن را در `WORDPRESS_WEBHOOK_URL` داخل `config.php` قرار دهید تا هر بار کاربری دانلود کرد به صورت خودکار به وردپرس اطلاع داده شود.

---

## ۳. آپدیت نسخه جدید در آینده

1. فایل زیپ نسخه جدید ویندوز را داخل پوشه `downloads/` آپلود کنید.
2. مقادیر `WIN_VERSION`، `WIN_FILENAME`، `WIN_SIZE_MB` و `WIN_SHA256` را در `config.php` به‌روزرسانی کنید.
