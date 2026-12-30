<?php
/**
 * Helper script to request all fingerprint templates from ZKTeco F18 / ADMS device.
 * 
 * Run via terminal:
 *   php query_fingerprints.php
 */

$cmdFile = __DIR__ . '/iclock_logs/pending_commands.txt';
$logDir  = __DIR__ . '/iclock_logs';

if (!is_dir($logDir)) {
    mkdir($logDir, 0777, true);
}

// Command C:101 to query all fingerprint templates
$command = "C:101:DATA QUERY FINGERTMP\n";
file_put_contents($cmdFile, $command);

echo "SUCCESS: Queued command to request all fingerprints from F18!\n";
echo "When F18 sends its next heartbeat (within 15 seconds), it will send all fingerprints to server.\n";
echo "Parsed fingerprints will save to: iclock_logs/iclock_fingerprints.json\n";
