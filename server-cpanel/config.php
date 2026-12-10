<?php
/**
 * KHS DualSound Landing & Analytics Tracker Configuration (cPanel Shared Hosting)
 * Domain: https://dualsound.aminkhs.com
 */

declare(strict_types=1);

define('SITE_URL', 'https://dualsound.aminkhs.com');

// Database driver: 'sqlite' (zero setup, recommended) or 'mysql'
define('DB_DRIVER', 'sqlite');
define('SQLITE_PATH', __DIR__ . '/storage/khs_dualsound.sqlite');

// Optional MySQL configuration if switching DB_DRIVER to 'mysql'
define('MYSQL_HOST', 'localhost');
define('MYSQL_DB', 'aminkhs_dualsound');
define('MYSQL_USER', 'aminkhs_dualsound_user');
define('MYSQL_PASS', '');

// Project & GitHub Metadata
define('APP_SLUG', 'khs-dualsound');
define('APP_TITLE', 'KHS DualSound');
define('APP_SUBTITLE', 'پخش همزمان صدا روی دو خروجی و همگام‌سازی موبایل و ویندوز');
define('GITHUB_REPO', 'aminkhs/khs-dualsound');
define('GITHUB_URL', 'https://github.com/aminkhs/khs-dualsound');

// Windows Release Metadata (matched to dist/khs-dualsound-windows-portable-v1.1.1.zip)
define('WIN_VERSION', '1.1.1');
define('WIN_FILENAME', 'khs-dualsound-windows-portable-v1.1.1.zip');
define('WIN_SIZE_MB', '68.4 MB');
define('WIN_SHA256', 'ed34a30402440ce149d456e5ef4aee20d6a2c3f047bd8138142d740b3f9cd0eb');

// Android Release Metadata (matched to dist/khs-dualsound-android-v1.1.1.apk)
define('APK_VERSION', '1.1.1');
define('APK_FILENAME', 'khs-dualsound-android-v1.1.1.apk');
define('APK_SIZE_MB', '1.45 MB');
define('APK_SHA256', 'cc2f49c25a38e5babd5bad95e40241d967c4b47d628bf461bcbde11ed20c317f');

// WordPress (aminkhs.com) Tracker Integration
define('STATS_PUBLIC_SUMMARY', true);
define('STATS_API_KEY', '');
define('WORDPRESS_WEBHOOK_URL', '');
define('ALLOWED_CORS_ORIGINS', [
    'https://aminkhs.com',
    'https://www.aminkhs.com',
    'https://dualsound.aminkhs.com',
]);

function khs_download_catalog(): array {
    return [
        'windows' => [
            'label' => 'Windows 10/11 (x64 Portable)',
            'version' => WIN_VERSION,
            'filename' => WIN_FILENAME,
            'size_mb' => WIN_SIZE_MB,
            'sha256' => WIN_SHA256,
            'mime' => 'application/zip',
        ],
        'android' => [
            'label' => 'Android 8+ (APK)',
            'version' => APK_VERSION,
            'filename' => APK_FILENAME,
            'size_mb' => APK_SIZE_MB,
            'sha256' => APK_SHA256,
            'mime' => 'application/vnd.android.package-archive',
        ],
    ];
}
