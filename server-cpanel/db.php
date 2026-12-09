<?php
declare(strict_types=1);

require_once __DIR__ . '/config.php';

function khs_db(): PDO {
    static $pdo = null;
    if ($pdo !== null) {
        return $pdo;
    }

    if (DB_DRIVER === 'mysql') {
        $dsn = 'mysql:host=' . MYSQL_HOST . ';dbname=' . MYSQL_DB . ';charset=utf8mb4';
        $pdo = new PDO($dsn, MYSQL_USER, MYSQL_PASS, [
            PDO::ATTR_ERRMODE => PDO::ERRMODE_EXCEPTION,
            PDO::ATTR_DEFAULT_FETCH_MODE => PDO::FETCH_ASSOC,
            PDO::ATTR_EMULATE_PREPARES => false,
        ]);
        khs_init_mysql_schema($pdo);
    } else {
        $dir = dirname(SQLITE_PATH);
        if (!is_dir($dir)) {
            @mkdir($dir, 0750, true);
        }
        $pdo = new PDO('sqlite:' . SQLITE_PATH, null, null, [
            PDO::ATTR_ERRMODE => PDO::ERRMODE_EXCEPTION,
            PDO::ATTR_DEFAULT_FETCH_MODE => PDO::FETCH_ASSOC,
        ]);
        $pdo->exec('PRAGMA journal_mode = WAL;');
        $pdo->exec('PRAGMA busy_timeout = 5000;');
        khs_init_sqlite_schema($pdo);
    }

    return $pdo;
}

function khs_init_sqlite_schema(PDO $pdo): void {
    $pdo->exec("
        CREATE TABLE IF NOT EXISTS page_visits (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            page_path TEXT NOT NULL DEFAULT '/',
            ip_hash TEXT NOT NULL,
            referrer TEXT NOT NULL DEFAULT '',
            utm_source TEXT NOT NULL DEFAULT '',
            utm_campaign TEXT NOT NULL DEFAULT '',
            user_agent TEXT NOT NULL DEFAULT '',
            created_at INTEGER NOT NULL
        );
        CREATE INDEX IF NOT EXISTS idx_visits_created ON page_visits(created_at);
        CREATE INDEX IF NOT EXISTS idx_visits_ip ON page_visits(ip_hash);

        CREATE TABLE IF NOT EXISTS download_events (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            platform TEXT NOT NULL,
            version TEXT NOT NULL DEFAULT '',
            filename TEXT NOT NULL DEFAULT '',
            ip_hash TEXT NOT NULL,
            referrer TEXT NOT NULL DEFAULT '',
            utm_source TEXT NOT NULL DEFAULT '',
            user_agent TEXT NOT NULL DEFAULT '',
            created_at INTEGER NOT NULL
        );
        CREATE INDEX IF NOT EXISTS idx_downloads_created ON download_events(created_at);
        CREATE INDEX IF NOT EXISTS idx_downloads_platform ON download_events(platform);

        CREATE TABLE IF NOT EXISTS custom_events (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            event_name TEXT NOT NULL,
            label TEXT NOT NULL DEFAULT '',
            meta_json TEXT NOT NULL DEFAULT '{}',
            ip_hash TEXT NOT NULL,
            created_at INTEGER NOT NULL
        );
        CREATE INDEX IF NOT EXISTS idx_custom_created ON custom_events(created_at);
        CREATE INDEX IF NOT EXISTS idx_custom_event ON custom_events(event_name);
    ");
}

function khs_init_mysql_schema(PDO $pdo): void {
    $pdo->exec("
        CREATE TABLE IF NOT EXISTS page_visits (
            id BIGINT AUTO_INCREMENT PRIMARY KEY,
            page_path VARCHAR(128) NOT NULL DEFAULT '/',
            ip_hash CHAR(64) NOT NULL,
            referrer VARCHAR(255) NOT NULL DEFAULT '',
            utm_source VARCHAR(80) NOT NULL DEFAULT '',
            utm_campaign VARCHAR(80) NOT NULL DEFAULT '',
            user_agent VARCHAR(240) NOT NULL DEFAULT '',
            created_at BIGINT NOT NULL,
            INDEX idx_visits_created (created_at),
            INDEX idx_visits_ip (ip_hash)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

        CREATE TABLE IF NOT EXISTS download_events (
            id BIGINT AUTO_INCREMENT PRIMARY KEY,
            platform VARCHAR(32) NOT NULL,
            version VARCHAR(32) NOT NULL DEFAULT '',
            filename VARCHAR(180) NOT NULL DEFAULT '',
            ip_hash CHAR(64) NOT NULL,
            referrer VARCHAR(255) NOT NULL DEFAULT '',
            utm_source VARCHAR(80) NOT NULL DEFAULT '',
            user_agent VARCHAR(240) NOT NULL DEFAULT '',
            created_at BIGINT NOT NULL,
            INDEX idx_downloads_created (created_at),
            INDEX idx_downloads_platform (platform)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

        CREATE TABLE IF NOT EXISTS custom_events (
            id BIGINT AUTO_INCREMENT PRIMARY KEY,
            event_name VARCHAR(64) NOT NULL,
            label VARCHAR(120) NOT NULL DEFAULT '',
            meta_json TEXT NOT NULL,
            ip_hash CHAR(64) NOT NULL,
            created_at BIGINT NOT NULL,
            INDEX idx_custom_created (created_at),
            INDEX idx_custom_event (event_name)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
    ");
}

function khs_client_ip_hash(string $salt): string {
    $ip = $_SERVER['HTTP_CF_CONNECTING_IP']
        ?? explode(',', (string)($_SERVER['HTTP_X_FORWARDED_FOR'] ?? ''))[0]
        ?: ($_SERVER['REMOTE_ADDR'] ?? 'unknown');
    return hash('sha256', $salt . '|' . trim((string)$ip));
}

function khs_clean_param(string $val, int $maxLen = 80): string {
    $clean = preg_replace('/[\r\n\t]+/', ' ', trim($val)) ?? '';
    return function_exists('mb_substr') ? mb_substr($clean, 0, $maxLen) : substr($clean, 0, $maxLen);
}

function khs_send_cors_headers(): void {
    $origin = (string)($_SERVER['HTTP_ORIGIN'] ?? '');
    $allowed = defined('ALLOWED_CORS_ORIGINS') ? ALLOWED_CORS_ORIGINS : [];

    if ($origin !== '' && in_array($origin, $allowed, true)) {
        header('Access-Control-Allow-Origin: ' . $origin);
        header('Vary: Origin');
    } elseif (defined('STATS_PUBLIC_SUMMARY') && STATS_PUBLIC_SUMMARY) {
        header('Access-Control-Allow-Origin: *');
    }
    header('Access-Control-Allow-Methods: GET, POST, OPTIONS');
    header('Access-Control-Allow-Headers: Content-Type, X-KHS-Key, Authorization');
}

function khs_notify_wp_webhook(array $payload): void {
    if (!defined('WORDPRESS_WEBHOOK_URL') || WORDPRESS_WEBHOOK_URL === '') {
        return;
    }

    try {
        $json = json_encode($payload, JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES);
        if ($json === false) {
            return;
        }

        if (function_exists('curl_init')) {
            $ch = curl_init(WORDPRESS_WEBHOOK_URL);
            if ($ch !== false) {
                curl_setopt_array($ch, [
                    CURLOPT_POST => true,
                    CURLOPT_POSTFIELDS => $json,
                    CURLOPT_HTTPHEADER => ['Content-Type: application/json'],
                    CURLOPT_RETURNTRANSFER => true,
                    CURLOPT_CONNECTTIMEOUT => 1,
                    CURLOPT_TIMEOUT => 2,
                ]);
                @curl_exec($ch);
                @curl_close($ch);
                return;
            }
        }

        $ctx = stream_context_create([
            'http' => [
                'method' => 'POST',
                'header' => "Content-Type: application/json\r\n",
                'content' => $json,
                'timeout' => 2,
            ],
        ]);
        @file_get_contents(WORDPRESS_WEBHOOK_URL, false, $ctx);
    } catch (Throwable $e) {
        // Never fail the request if webhook endpoint is unreachable
    }
}
