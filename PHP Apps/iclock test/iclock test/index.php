<?php
/**
 * Standalone Raw PHP Server Script for ZKTeco ADMS (iClock / Push SDK) Devices
 *
 * How to run:
 *   php -S 0.0.0.0:8001 index.php
 *
 * Description:
 *   - Listens to incoming HTTP requests from ZKTeco iClock & F18 ADMS biometric devices.
 *   - Responds to configuration handshake requests (registry/cdata options).
 *   - Serves queued commands on heartbeat polls (getrequest & cdata polls).
 *   - Parses device registration details into 'iclock_logs/iclock_devices.json'.
 *   - Parses ATTLOG & rtlog attendance records into 'iclock_logs/iclock_punches.json'.
 *   - Parses USERINFO user profiles into 'iclock_logs/iclock_users.json'.
 *   - Parses FINGERTMP fingerprint templates into 'iclock_logs/iclock_fingerprints.json'.
 *   - Logs all incoming requests into 'iclock_logs/iclock_device_responses.log'.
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

$responseLogFile    = $logDir . '/iclock_device_responses.log';
$punchesJsonFile     = $logDir . '/iclock_punches.json';
$devicesJsonFile     = $logDir . '/iclock_devices.json';
$usersJsonFile       = $logDir . '/iclock_users.json';
$fingerprintsFile    = $logDir . '/iclock_fingerprints.json';
$pendingCommandsFile = $logDir . '/pending_commands.txt';

// Default ADMS Response
$responseText = "OK";
$contentType  = "text/plain";
$statusCode   = 200;

// Determine request type
$isOptionRequest = ($method === 'GET') && (str_contains($requestUri, 'options=all') || str_contains($requestUri, 'registry'));
$isCommandPoll   = ($method === 'GET') && (str_contains($requestUri, 'getrequest') || (str_contains($requestUri, 'cdata') && !$isOptionRequest && empty($table)));

// 1. Initial Handshake Options Request (Triggered ONLY when options=all is requested)
if ($isOptionRequest) {
    $responseText  = "GET OPTION FROM: {$sn}\n";
    $responseText .= "Stamp=1\n";
    $responseText .= "OpStamp=1\n";
    $responseText .= "PhotoStamp=1\n";
    $responseText .= "ErrorDelay=30\n";
    $responseText .= "Delay=15\n";             // Ping interval = 15s
    $responseText .= "TransTimes=00:00;14:00\n";
    $responseText .= "TransInterval=1\n";
    $responseText .= "TransFlag=1111111111\n"; // Enable all push data types
    $responseText .= "Realtime=1\n";           // Real-time pushing
    $responseText .= "ServerVer=3.4.1 2010-03-06\n";
    $responseText .= "PushProtVer=2.4.1\n";
    $responseText .= "TimeZone=6\n";           // GMT+6 Bangladesh
    $responseText .= "RegistryCode=1\n";
}

// 2. Heartbeat & Command Polling (/iclock/getrequest or periodic /iclock/cdata poll)
elseif ($isCommandPoll) {
    if (file_exists($pendingCommandsFile) && filesize($pendingCommandsFile) > 0) {
        $command = trim(file_get_contents($pendingCommandsFile));
        if (!empty($command)) {
            $responseText = $command;
            // Clear pending command after serving
            file_put_contents($pendingCommandsFile, '');
        }
    }
}

// 3. Device Registration POST (/iclock/registry)
if (str_contains($requestUri, 'registry') && $method === 'POST') {
    $responseText = "RegistryCode=" . $sn . "\n";

    if (!empty(trim($rawBody))) {
        $deviceInfo = [
            'device_sn'     => $sn,
            'registered_at' => date('Y-m-d H:i:s'),
        ];
        $pairs = explode(',', trim($rawBody));
        foreach ($pairs as $pair) {
            $kv = explode('=', $pair, 2);
            if (count($kv) === 2) {
                $key = trim(ltrim($kv[0], '~'));
                $val = trim($kv[1]);
                $deviceInfo[$key] = $val;
            }
        }

        $existingDevices = file_exists($devicesJsonFile) ? (json_decode(file_get_contents($devicesJsonFile), true) ?? []) : [];
        $existingDevices[$sn] = $deviceInfo;
        file_put_contents($devicesJsonFile, json_encode($existingDevices, JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES));
    }
}

// 4. Parse Fingerprint Templates (FINGERTMP / BIODATA / template)
if (($table === 'FINGERTMP' || $table === 'BIODATA' || $table === 'template') && !empty(trim($rawBody))) {
    $lines        = explode("\n", str_replace("\r", "", trim($rawBody)));
    $fingerprints = [];

    foreach ($lines as $line) {
        $line = trim($line);
        if (empty($line)) continue;

        $item  = ['device_sn' => $sn, 'received_at' => date('Y-m-d H:i:s')];
        $parts = preg_split('/\s+/', $line);
        foreach ($parts as $part) {
            $kv = explode('=', $part, 2);
            if (count($kv) === 2) {
                $item[trim($kv[0])] = trim($kv[1]);
            }
        }
        if (isset($item['PIN']) || isset($item['pin']) || isset($item['UserPIN'])) {
            $fingerprints[] = $item;
        }
    }

    if (!empty($fingerprints)) {
        $existing = file_exists($fingerprintsFile) ? json_decode(file_get_contents($fingerprintsFile), true) : [];
        file_put_contents($fingerprintsFile, json_encode(array_merge($existing, $fingerprints), JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES));
    }
}

// 5. Parse User Profiles (USERINFO / user)
if (($table === 'USERINFO' || $table === 'user') && !empty(trim($rawBody))) {
    $lines = explode("\n", str_replace("\r", "", trim($rawBody)));
    $users = [];

    foreach ($lines as $line) {
        $line = trim($line);
        if (empty($line)) continue;

        $user  = ['device_sn' => $sn, 'received_at' => date('Y-m-d H:i:s')];
        $parts = preg_split('/\s+/', $line);
        foreach ($parts as $part) {
            $kv = explode('=', $part, 2);
            if (count($kv) === 2) {
                $user[trim($kv[0])] = trim($kv[1]);
            }
        }
        if (isset($user['PIN']) || isset($user['pin'])) {
            $users[] = $user;
        }
    }

    if (!empty($users)) {
        $existing = file_exists($usersJsonFile) ? (json_decode(file_get_contents($usersJsonFile), true) ?? []) : [];
        file_put_contents($usersJsonFile, json_encode(array_merge($existing, $users), JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES));
    }
}

// 6. Parse Real-Time Access Logs (rtlog - F18 Access Control Punches)
if ($table === 'rtlog' && !empty(trim($rawBody))) {
    $lines   = explode("\n", str_replace("\r", "", trim($rawBody)));
    $punches = [];

    foreach ($lines as $line) {
        $line = trim($line);
        if (empty($line)) continue;

        $timeVal = '';
        if (preg_match('/time=(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2})/', $line, $matches)) {
            $timeVal = $matches[1];
        }

        $item = [
            'device_sn'   => $sn,
            'device_time' => $timeVal,
            'timestamp'   => $timeVal,
            'received_at' => date('Y-m-d H:i:s'),
        ];

        $parts = preg_split('/\s+/', $line);
        foreach ($parts as $part) {
            $kv = explode('=', $part, 2);
            if (count($kv) === 2) {
                $key = strtolower(trim($kv[0]));
                $val = trim($kv[1]);
                if ($key !== 'time') {
                    $item[$key] = $val;
                }
            }
        }

        $item['user_pin']    = $item['pin'] ?? null;
        $item['card_no']     = $item['cardno'] ?? null;
        $item['verify_type'] = $item['verifytype'] ?? null;
        $item['status']      = $item['inoutstatus'] ?? '0';

        $punches[] = $item;
    }

    if (!empty($punches)) {
        $existing = file_exists($punchesJsonFile) ? (json_decode(file_get_contents($punchesJsonFile), true) ?? []) : [];
        file_put_contents($punchesJsonFile, json_encode(array_merge($existing, $punches), JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES));
    }
}

// 7. Parse Standard Attendance Logs (ATTLOG - iClock Punches)
if ($table === 'ATTLOG' && !empty(trim($rawBody))) {
    $lines   = explode("\n", str_replace("\r", "", trim($rawBody)));
    $punches = [];

    foreach ($lines as $line) {
        $line = trim($line);
        if (empty($line)) continue;

        $parts = explode("\t", $line);
        if (count($parts) >= 2) {
            $deviceTime = $parts[1] ?? null;
            $punches[]  = [
                'device_sn'   => $sn,
                'user_pin'    => $parts[0] ?? null,
                'device_time' => $deviceTime,
                'timestamp'   => $deviceTime,
                'status'      => $parts[2] ?? '0',
                'verify_type' => $parts[3] ?? '1',
                'work_code'   => $parts[4] ?? '0',
                'received_at' => date('Y-m-d H:i:s'),
            ];
        }
    }

    if (!empty($punches)) {
        $existing = file_exists($punchesJsonFile) ? (json_decode(file_get_contents($punchesJsonFile), true) ?? []) : [];
        file_put_contents($punchesJsonFile, json_encode(array_merge($existing, $punches), JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES));
    }
}

// 8. Log ALL incoming device requests to response log file
$logEntry  = "[" . date('Y-m-d H:i:s') . "] METHOD: {$method} | URI: {$requestUri} | SN: {$sn} | TABLE: {$table}\n";
if (!empty($rawBody)) {
    $logEntry .= "BODY:\n" . trim($rawBody) . "\n";
}
$logEntry .= "RESPONSE ({$statusCode}):\n{$responseText}\n";
$logEntry .= str_repeat("-", 80) . "\n\n";

file_put_contents($responseLogFile, $logEntry, FILE_APPEND);

// Output HTTP response to device
http_response_code($statusCode);
header("Content-Type: {$contentType}");
echo $responseText;
exit;
