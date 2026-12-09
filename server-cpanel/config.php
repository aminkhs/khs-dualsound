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

// Windows Release Metadata (matched to dist/khs-dualsound-windows-portable-v1.0.0.zip)
define('WIN_VERSION', '1.0.0');
define('WIN_FILENAME', 'khs-dualsound-windows-portable-v1.0.0.zip');
define('WIN_SIZE_MB', '68.3 MB');
define('WIN_SHA256', '8de4f4d271b59f66766b2d6f287a27fe8175009f932f15915e87cb23887874d0');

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
