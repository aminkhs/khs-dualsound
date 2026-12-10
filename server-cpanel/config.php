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
define('APP_SUBTITLE', 'پخش همزمان صدا روی دو خروجی در ویندوز');
define('GITHUB_REPO', 'aminkhs/khs-dualsound');
define('GITHUB_URL', 'https://github.com/aminkhs/khs-dualsound');

// Windows Release Metadata (matched to dist/khs-dualsound-windows-portable-v1.0.1.zip)
define('WIN_VERSION', '1.0.1');
define('WIN_FILENAME', 'khs-dualsound-windows-portable-v1.0.1.zip');
define('WIN_SIZE_MB', '68.3 MB');
define('WIN_SHA256', '2e8f4c2afe2ecc060dc2c72b530faf3753a732f1262e78fdf6a466f207791e72');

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
            'mime' => 'application/zip',
        ],
    ];
}
