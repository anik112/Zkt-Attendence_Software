using Npgsql;
using System;
using System.Globalization;
using System.IO;

namespace ZKT_DATA_FROM_POSTGSQL
{
    class Program
    {
        static void Main(string[] args)
        {
            // ============================================
            // GET FROM DATE
            // ============================================
            DateTime fromDate;

            while (true)
            {
                Console.Write("Enter From Date (DDMMYYYY): ");

                string input = Console.ReadLine();

                if (DateTime.TryParseExact(
                    input,
                    "ddMMyyyy",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out fromDate))
                {
                    break;
                }

                Console.WriteLine(
                    "Invalid date. Please use DDMMYYYY.");
            }

            // ============================================
            // GET TO DATE
            // ============================================
            DateTime toDate;

            while (true)
            {
                Console.Write("Enter To Date (DDMMYYYY): ");

                string input = Console.ReadLine();

                if (DateTime.TryParseExact(
                    input,
                    "ddMMyyyy",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out toDate))
                {
                    break;
                }

                Console.WriteLine(
                    "Invalid date. Please use DDMMYYYY.");
            }

            // ============================================
            // VALIDATE DATE RANGE
            // ============================================
            if (fromDate > toDate)
            {
                Console.WriteLine();
                Console.WriteLine(
                    "ERROR: From Date cannot be greater than To Date.");

                Console.ReadKey();
                return;
            }

           /* //======= For amex server
            * string connectionString =
            "Host=127.0.0.1;" +
            "Port=7496;" +
            "Database=biotime;" +
            "Username=postgres;" +
            "Password=amex;";
           */
            
            //======= For server =========
            string connectionString =
                "Host=127.0.0.1;" +
                "Port=7496;" +
                "Database=biotime;" +
                "Username=postgres;" +
                "Password=zktAdmin123;";

            string outputDirectory = @"D:\DATA";

            try
            {
                // ============================================
                // CREATE OUTPUT DIRECTORY
                // ============================================
                if (!Directory.Exists(outputDirectory))
                {
                    Directory.CreateDirectory(outputDirectory);
                }

                // ============================================
                // FILE NAME
                // Example:
                // ZKT_20260901_20260922_083015.txt
                // ============================================
                string fileName =
                    "ZKT_" +
                    fromDate.ToString("yyyyMMdd") +
                    "_" +
                    toDate.ToString("yyyyMMdd") +
                    "_" +
                    DateTime.Now.ToString("HHmmss") +
                    ".txt";

                string filePath =
                    Path.Combine(outputDirectory, fileName);

                Console.WriteLine();
                Console.WriteLine("Connecting to PostgreSQL...");

                using (var connection =
                    new NpgsqlConnection(connectionString))
                {
                    connection.Open();

                    Console.WriteLine(
                        "PostgreSQL connected successfully!");

                    /* //==========chnage in 28-dec-2026
                     * string sql = @"
                         SELECT    '101:'
                                || LPAD(EMP_CODE, 10, '0')
                                || ':'
                                || TO_CHAR(PUNCH_TIME AT TIME ZONE 'Asia/Dhaka', 'YYYYMMDD')
                                || ':'
                                || TO_CHAR(PUNCH_TIME AT TIME ZONE 'Asia/Dhaka', 'HH24MISS')
                                || ':11' AS punch
                         FROM ICLOCK_TRANSACTION
                         WHERE PUNCH_TIME >= @fromDate
                           AND PUNCH_TIME < @toDate + INTERVAL '1 day'
                         ORDER BY ID ASC";*/

                    string sql = @"
                                SELECT
                                    '101:'
                                    || LPAD(EMP_CODE::TEXT, 10, '0')
                                    || ':'
                                    || TO_CHAR(PUNCH_TIME AT TIME ZONE 'Asia/Dhaka', 'YYYYMMDD')
                                    || ':'
                                    || TO_CHAR(PUNCH_TIME AT TIME ZONE 'Asia/Dhaka', 'HH24MISS')
                                    || ':11' AS punch
                                FROM ICLOCK_TRANSACTION
                                WHERE PUNCH_TIME >= (
                                    @fromDate::timestamp AT TIME ZONE 'Asia/Dhaka'
                                )
                                AND PUNCH_TIME < (
                                    (@toDate::timestamp + INTERVAL '1 day')
                                    AT TIME ZONE 'Asia/Dhaka'
                                )
                                ORDER BY ID ASC";

                    using (var command =
                        new NpgsqlCommand(sql, connection))
                    {
                        /* //========= change 28-Dec-2026
                         * command.Parameters.AddWithValue(
                            "@fromDate",
                            fromDate);

                        command.Parameters.AddWithValue(
                            "@toDate",
                            toDate);*/
                        command.Parameters.AddWithValue(
                            "@fromDate",
                            NpgsqlTypes.NpgsqlDbType.Timestamp,
                            fromDate.Date
                        );

                        command.Parameters.AddWithValue(
                            "@toDate",
                            NpgsqlTypes.NpgsqlDbType.Timestamp,
                            toDate.Date
                        );

                        using (var reader =
                            command.ExecuteReader())
                        {
                            using (StreamWriter writer =
                                new StreamWriter(filePath, false))
                            {
                                int recordCount = 0;

                                while (reader.Read())
                                {
                                    string punch =
                                        reader["punch"].ToString();

                                    Console.WriteLine(punch);

                                    writer.WriteLine(punch);

                                    recordCount++;
                                }

                                Console.WriteLine();
                                Console.WriteLine(
                                    "Total records: " +
                                    recordCount);

                                Console.WriteLine();
                                Console.WriteLine(
                                    "File created successfully:");

                                Console.WriteLine(filePath);
                            }
                        }
                    }
                }
            }
            catch (NpgsqlException ex)
            {
                Console.WriteLine();
                Console.WriteLine("POSTGRESQL ERROR:");
                Console.WriteLine(ex.Message);
            }
            catch (IOException ex)
            {
                Console.WriteLine();
                Console.WriteLine("FILE ERROR:");
                Console.WriteLine(ex.Message);
            }
            catch (Exception ex)
            {
                Console.WriteLine();
                Console.WriteLine("GENERAL ERROR:");
                Console.WriteLine(ex.Message);
            }

            Console.WriteLine();
            Console.WriteLine("Press any key to exit...");
            Console.ReadKey();
        }
    }
}