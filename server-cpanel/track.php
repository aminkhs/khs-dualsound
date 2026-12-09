<?php
/**
 * Custom Event Tracker Endpoint:
 *   POST /api/track (or /track.php)
 *   Body: {"event": "cta_click", "label": "hero_download", "meta": {...}}
 */

declare(strict_types=1);

require_once __DIR__ . '/db.php';

khs_send_cors_headers();
header('Content-Type: application/json; charset=utf-8');

if (($_SERVER['REQUEST_METHOD'] ?? 'GET') === 'OPTIONS') {
    http_response_code(204);
    exit;
}

if (($_SERVER['REQUEST_METHOD'] ?? 'GET') !== 'POST') {
    http_response_code(405);
    echo json_encode(['ok' => false, 'error' => 'Method not allowed']);
    exit;
}

$raw = file_get_contents('php://input');
if ($raw === false || $raw === '' || strlen($raw) > 8192) {
    http_response_code(400);
    echo json_encode(['ok' => false, 'error' => 'Invalid payload']);
    exit;
}

$data = json_decode($raw, true);
if (!is_array($data) || empty($data['event']) || !is_string($data['event'])) {
    http_response_code(400);
    echo json_encode(['ok' => false, 'error' => 'Missing event name']);
    exit;
}

$eventName = preg_replace('/[^a-zA-Z0-9_.:-]/', '', $data['event']) ?? '';
$eventName = substr($eventName, 0, 64);
if ($eventName === '') {
    http_response_code(400);
    echo json_encode(['ok' => false, 'error' => 'Invalid event name']);
    exit;
}

$label = is_string($data['label'] ?? null) ? khs_clean_param($data['label'], 120) : '';
$metaJson = '{}';
if (isset($data['meta']) && is_array($data['meta'])) {
    $encoded = json_encode($data['meta'], JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES);
    if ($encoded !== false && strlen($encoded) <= 2048) {
        $metaJson = $encoded;
    }
}

try {
    $pdo = khs_db();
    $ipHash = khs_client_ip_hash('evt');
    $now = (int) floor(microtime(true) * 1000);

    $stmt = $pdo->prepare(
        'INSERT INTO custom_events (event_name, label, meta_json, ip_hash, created_at)
         VALUES (?, ?, ?, ?, ?)'
    );
    $stmt->execute([$eventName, $label, $metaJson, $ipHash, $now]);

    echo json_encode(['ok' => true]);
} catch (Throwable $e) {
    http_response_code(500);
    echo json_encode(['ok' => false]);
}
