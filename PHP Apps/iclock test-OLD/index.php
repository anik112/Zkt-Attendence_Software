<?php
/**
 * Standalone Raw PHP Server Script for ZKTeco ADMS (iClock) Devices
 *
 * How to run:
 *   php -S 0.0.0.0:8000 iclock_server.php
 *
 * Description:
 *   - Listens to incoming HTTP requests from ZKTeco iClock/ADMS biometric devices.
 *   - Responds to configuration handshake requests (registry/cdata options).
 *   - Parses tab-separated ATTLOG punch records and appends them to 'iclock_logs/iclock_punches.json'.
 *   - Logs all raw device requests and responses into 'iclock_logs/iclock_device_responses.log'.
 */

date_default_timezone_set('Asia/Dhaka');

// Extract request parameters
$requestUri = $_SERVER['REQUEST_URI'] ?? '';
$method     = $_SERVER['REQUEST_METHOD'] ?? 'GET';
$sn         = $_GET['SN'] ?? 'UNKNOWN';
$table      = $_GET['table'] ?? '';
$rawBody    = file_get_contents('php://input');

// Ensure log directory exists
$logDir = __DIR__ . '/iclock_logs';
if (!is_dir($logDir)) {
    mkdir($logDir, 0777, true);
}

$responseLogFile = $logDir . '/iclock_device_responses.log';
$punchesJsonFile = $logDir . '/iclock_punches.json';

// Default ADMS Response
$responseText = "OK";
$contentType  = "text/plain";
$statusCode   = 200;

// 1. Configuration Handshake (For both registry and legacy cdata option requests)
if ($method === 'GET' && (str_contains($requestUri, 'registry') || str_contains($requestUri, 'cdata'))) {
    $responseText  = "GET OPTION FROM: {$sn}\n";
    $responseText .= "Delay=15\n";             // Ping every 15 seconds
    $responseText .= "ErrorDelay=30\n";        // Wait 30 seconds on error
    $responseText .= "Realtime=1\n";           // Enable real-time syncing
    $responseText .= "TransFlag=1111000000\n"; // Standard push flags
    $responseText .= "TimeZone=6\n";           // Lock to Bangladesh (+06:00)
}

// 2. Parse ATTLOG (Attendance Logs)
if ($table === 'ATTLOG' && !empty(trim($rawBody))) {
    $lines   = explode("\n", str_replace("\r", "", trim($rawBody)));
    $punches = [];

    foreach ($lines as $line) {
        $line = trim($line);
        if (empty($line)) {
            continue;
        }

        $parts = explode("\t", $line);
        if (count($parts) >= 2) {
            $deviceTime = $parts[1] ?? null;
            $punches[]  = [
                'device_sn'   => $sn,
                'user_pin'    => $parts[0] ?? null,
                'device_time' => $deviceTime,
                'timestamp'   => $deviceTime,
                'status'      => $parts[2] ?? '0', // 0=Check-in, 1=Check-out
                'verify_type' => $parts[3] ?? '1', // 1=Fingerprint, 15=Face, 4=Card
                'work_code'   => $parts[4] ?? '0',
                'received_at' => date('Y-m-d H:i:s'),
            ];
        }
    }

    if (!empty($punches)) {
        $existingPunches = [];
        if (file_exists($punchesJsonFile)) {
            $existingPunches = json_decode(file_get_contents($punchesJsonFile), true) ?? [];
        }
        $mergedPunches = array_merge($existingPunches, $punches);
        file_put_contents($punchesJsonFile, json_encode($mergedPunches, JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES));
    }
}

// 3. Log device request & response details
$logEntry  = "[" . date('Y-m-d H:i:s') . "] METHOD: {$method} | URI: {$requestUri} | SN: {$sn} | TABLE: {$table}\n";
if (!empty($rawBody)) {
    $logEntry .= "BODY:\n" . trim($rawBody) . "\n";
}
$logEntry .= "RESPONSE ({$statusCode}):\n{$responseText}\n";
$logEntry .= str_repeat("-", 80) . "\n\n";

file_put_contents($responseLogFile, $logEntry, FILE_APPEND);

// 4. Output HTTP response to device
http_response_code($statusCode);
header("Content-Type: {$contentType}");
echo $responseText;
exit;
