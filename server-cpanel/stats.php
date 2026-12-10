<?php
/**
 * Stats & WordPress Integration API:
 *   GET /api/stats (or /stats.php)
 *   GET /api/health (or /stats.php?health=1)
 *
 * Designed to be queried directly by WordPress on aminkhs.com to highlight
 * KHS DualSound live download & visit metrics.
 */

declare(strict_types=1);

require_once __DIR__ . '/db.php';

khs_send_cors_headers();
header('Content-Type: application/json; charset=utf-8');
header('Cache-Control: no-store, max-age=0');

if (($_SERVER['REQUEST_METHOD'] ?? 'GET') === 'OPTIONS') {
    http_response_code(204);
    exit;
}

if (isset($_GET['health'])) {
    echo json_encode([
        'ok' => true,
        'app' => APP_SLUG,
        'version' => WIN_VERSION,
        'site' => SITE_URL,
    ], JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES);
    exit;
}

if (defined('STATS_API_KEY') && STATS_API_KEY !== '') {
    $provided = (string)($_GET['key'] ?? ($_SERVER['HTTP_X_KHS_KEY'] ?? ''));
    if (!STATS_PUBLIC_SUMMARY && !hash_equals(STATS_API_KEY, $provided)) {
        http_response_code(401);
        echo json_encode(['ok' => false, 'error' => 'Unauthorized'], JSON_UNESCAPED_UNICODE);
        exit;
    }
}

try {
    $pdo = khs_db();
    $nowMs = (int) floor(microtime(true) * 1000);
    $dayMs = 86400 * 1000;

    $totalDownloads = (int) $pdo->query('SELECT COUNT(*) FROM download_events')->fetchColumn();

    $stmt24h = $pdo->prepare('SELECT COUNT(*) FROM download_events WHERE created_at >= ?');
    $stmt24h->execute([$nowMs - $dayMs]);
    $downloads24h = (int) $stmt24h->fetchColumn();

    $stmt7d = $pdo->prepare('SELECT COUNT(*) FROM download_events WHERE created_at >= ?');
    $stmt7d->execute([$nowMs - (7 * $dayMs)]);
    $downloads7d = (int) $stmt7d->fetchColumn();

    $stmt30d = $pdo->prepare('SELECT COUNT(*) FROM download_events WHERE created_at >= ?');
    $stmt30d->execute([$nowMs - (30 * $dayMs)]);
    $downloads30d = (int) $stmt30d->fetchColumn();

    $totalVisits = (int) $pdo->query('SELECT COUNT(*) FROM page_visits')->fetchColumn();
    $uniqueVisitors = (int) $pdo->query('SELECT COUNT(DISTINCT ip_hash) FROM page_visits')->fetchColumn();
    $totalCustomEvents = (int) $pdo->query('SELECT COUNT(*) FROM custom_events')->fetchColumn();

    $byPlatform = ['windows' => 0, 'android' => 0];
    foreach ($pdo->query('SELECT platform, COUNT(*) AS cnt FROM download_events GROUP BY platform') as $row) {
        $byPlatform[(string)$row['platform']] = (int)$row['cnt'];
    }

    // 14-day daily breakdown (UTC date buckets)
    $start14dMs = $nowMs - (13 * $dayMs);
    $dlByDay = [];
    $stmtDlDaily = $pdo->prepare('SELECT created_at FROM download_events WHERE created_at >= ?');
    $stmtDlDaily->execute([$start14dMs]);
    foreach ($stmtDlDaily as $row) {
        $d = gmdate('Y-m-d', (int) floor(((int)$row['created_at']) / 1000));
        $dlByDay[$d] = ($dlByDay[$d] ?? 0) + 1;
    }

    $visitsByDay = [];
    $stmtVisDaily = $pdo->prepare('SELECT created_at FROM page_visits WHERE created_at >= ?');
    $stmtVisDaily->execute([$start14dMs]);
    foreach ($stmtVisDaily as $row) {
        $d = gmdate('Y-m-d', (int) floor(((int)$row['created_at']) / 1000));
        $visitsByDay[$d] = ($visitsByDay[$d] ?? 0) + 1;
    }

    $daily14d = [];
    for ($i = 13; $i >= 0; $i--) {
        $dayStr = gmdate('Y-m-d', (int) floor(($nowMs - ($i * $dayMs)) / 1000));
        $daily14d[] = [
            'date' => $dayStr,
            'downloads' => $dlByDay[$dayStr] ?? 0,
            'visits' => $visitsByDay[$dayStr] ?? 0,
        ];
    }

    echo json_encode([
        'ok' => true,
        'project' => [
            'slug' => APP_SLUG,
            'title' => APP_TITLE,
            'subtitle' => APP_SUBTITLE,
            'domain' => SITE_URL,
            'github_url' => GITHUB_URL,
            'version' => WIN_VERSION,
            'platforms' => [
                'windows' => [
                    'version' => WIN_VERSION,
                    'size_mb' => WIN_SIZE_MB,
                    'sha256' => WIN_SHA256,
                    'download_url' => SITE_URL . '/download/windows',
                ],
                'android' => [
                    'version' => APK_VERSION,
                    'size_mb' => APK_SIZE_MB,
                    'sha256' => APK_SHA256,
                    'download_url' => SITE_URL . '/download/android',
                ],
            ],
            'download_url' => SITE_URL . '/download/windows',
        ],
        'totals' => [
            'downloads' => $totalDownloads,
            'downloads_24h' => $downloads24h,
            'downloads_7d' => $downloads7d,
            'downloads_30d' => $downloads30d,
            'visits' => $totalVisits,
            'unique_visitors' => $uniqueVisitors,
            'custom_events' => $totalCustomEvents,
        ],
        'by_platform' => $byPlatform,
        'daily_14d' => $daily14d,
    ], JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES);
} catch (Throwable $e) {
    http_response_code(500);
    echo json_encode(['ok' => false, 'error' => 'Analytics unavailable'], JSON_UNESCAPED_UNICODE);
}
