using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using zkemkeeper;
using ZktAttendence.Core_Service;
using ZktAttendence.Utilitis;

using System.Threading;
using System.Runtime.InteropServices;

namespace ZktAttendence.Test
{
    public partial class WindowFrom : Form
    {
        private CoreZkt zkt; // make zkt libs object
        private CZKEM objZkt;  // make zkt libs object
        private String formatString = "105:00020001990:20191125:195420:11";
        private String zktFilePath = String.Empty; // Declare for file location
        private String workToDate = String.Empty; // declare to date variable
        private String workFromDate = String.Empty; // decalre from date variable
        private String workToTime = String.Empty;
        private String workFromTime = String.Empty;
        private DateTime workToTimePart;
        private DateTime workFromTimePart;
        private bool isClear = false;
        private List<MachineSelector> getMachineList = new List<MachineSelector>(); // call the array for store device info
        private List<MachineSelector> selectedMachineList = new List<MachineSelector>(); // call the array for store device info
        private CheckBox[] box;
        private DateTime finalFormat;
        private string connectionString =
                "Host=127.0.0.1;" +
                "Port=7496;" +
                "Database=biotime;" +
                "Username=postgres;" +
                "Password=zktAdmin123;";


        private bool _downloadRunning = false;
        private const int DEVICE_BATCH_SIZE = 5;
        private readonly object _logLock = new object();

        public WindowFrom(String setupFilePath)
        {
            InitializeComponent();
            this.zktFilePath = setupFilePath; // set ZKT path
            viewMachineList(); // view machine list in panel
            txtFromDate.Select(); // set date
            txtDateForClear.Text = DateTime.Now.ToString("dd/MM/yyyy");
            txtDateOfRTA.Text = DateTime.Now.ToString("dd/MM/yyyy");
        }

        //private void dgnBtnProcess_Click(object sender, EventArgs e)
        //{
        //    /*
        //     * Check From date is not empty
        //     * Check To date is not empty
        //     * Chekc from date month is not upper then to date month
        //     */

        //    if ((txtFromDate.Text != String.Empty)
        //        && (txtToDate.Text != String.Empty)
        //        && (int.Parse(txtFromDate.Text.Substring(3, 2)) <= int.Parse(txtToDate.Text.Substring(3, 2)))
        //    )
        //    {

        //        if ((txtFromTime.Text != String.Empty)
        //            && (txtToTime.Text != String.Empty))
        //        {
        //            workToTime = txtToTime.Text;
        //            workFromTime = txtFromTime.Text;

        //            workToTimePart = DateTime.ParseExact(workToTime, "HH:mm:ss",
        //                                CultureInfo.InvariantCulture);
        //            workFromTimePart = DateTime.ParseExact(workFromTime, "HH:mm:ss",
        //                                CultureInfo.InvariantCulture);

        //        }


        //        Console.WriteLine("In-String Format");
        //        Console.WriteLine("From Date: " + txtFromDate.Text.Substring(0, 2));
        //        setSelectedMachineList();
        //        int errorStatus = processStart();
        //        if (errorStatus == 1001)
        //        {
        //            setMsgInBox("\nPlease set the date between 30 days.");
        //        }
        //        else if (errorStatus == 1021)
        //        {
        //            setMsgInBox("\nInternal error occurred when data registering in file.");
        //        }
        //    }
        //    else
        //    {
        //        setMsgInBox("\nPlease set the date properly and try again.");
        //    }

        //}


        // ================ Add new process code 28-Dec-2026 ===========================
        private void WriteDownloadLog(string message)
        {
            try
            {
                string logDirectory = @"D:\DATA";

                if (!Directory.Exists(logDirectory))
                {
                    Directory.CreateDirectory(logDirectory);
                }

                string logFile = Path.Combine(
                    logDirectory,
                    "ZKT_Download_Log.txt"
                );

                string logMessage =
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                    + " - "
                    + message
                    + Environment.NewLine;

                lock (_logLock)
                {
                    File.AppendAllText(logFile, logMessage);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    "Download log error: " + ex.Message
                );
            }
        }



        private void SetStatusSafe(string message)
        {
            try
            {
                if (this.IsDisposed || !this.IsHandleCreated)
                    return;

                if (this.InvokeRequired)
                {
                    this.BeginInvoke(new Action(() =>
                    {
                        if (!this.IsDisposed)
                        {
                            setMsgInBox(message + Environment.NewLine);
                        }
                    }));
                }
                else
                {
                    setMsgInBox(message + Environment.NewLine);
                }
            }
            catch (ObjectDisposedException)
            {
                // Form has already been disposed.
            }
            catch (InvalidOperationException ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    "Status update error: " + ex.Message
                );
            }
        }


        private bool TryParseAttendanceDate(
                                string dateText,
                                out DateTime attendanceDate)
        {
            attendanceDate = DateTime.MinValue;

            if (string.IsNullOrWhiteSpace(dateText))
                return false;

            return DateTime.TryParseExact(
                dateText.Trim(),
                "dd/MM/yyyy HH:mm:ss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out attendanceDate
            );
        }

        private int ProcessDevicesInBatches(
            DateTime fromDate,
            DateTime toDate,
            List<MachineSelector> devices,
            bool clearMode)
        {
            string outputDirectory = @"D:\DATA";

            Directory.CreateDirectory(outputDirectory);

            string fileName = clearMode
                ? DateTime.Now.ToString("ddMMyyyyHHmmss") + "-CL.txt"
                : toDate.ToString("ddMMyyyy") +
                  DateTime.Now.ToString("HHmmss") + ".txt";

            string filePath = Path.Combine(outputDirectory, fileName);

            int successfulDevices = 0;
            int failedDevices = 0;
            long totalRecords = 0;

            int totalBatches = (int)Math.Ceiling(
                devices.Count / (double)DEVICE_BATCH_SIZE);

            WriteDownloadLog("DOWNLOAD START: " + devices.Count + " devices");
            SetStatusSafe("Output file: " + filePath);

            try
            {
                using (StreamWriter writer = new StreamWriter(
                    filePath,
                    false,
                    System.Text.Encoding.UTF8,
                    65536))
                {
                    for (int batch = 0; batch < totalBatches; batch++)
                    {
                        int start = batch * DEVICE_BATCH_SIZE;

                        int end = Math.Min(
                            start + DEVICE_BATCH_SIZE,
                            devices.Count);

                        SetStatusSafe(
                            "========== BATCH " +
                            (batch + 1) + "/" + totalBatches +
                            " ==========");

                        WriteDownloadLog(
                            "BATCH START: " + (batch + 1));

                        for (int i = start; i < end; i++)
                        {
                            MachineSelector device = devices[i];

                            string ip = device.getIpAddress();

                            int machineNumber =
                                device.getMachineNumber();

                            CZKEM deviceCom = null;

                            Core.CoreZktClass deviceZkt = null;

                            bool connected = false;

                            Stopwatch stopwatch = Stopwatch.StartNew();

                            try
                            {
                                SetStatusSafe(
                                    "Connecting: " + ip +
                                    " | Machine: " + machineNumber);

                                WriteDownloadLog(
                                    "CONNECT START: " + ip);

                                // Create separate COM instance per device.
                                deviceCom = new CZKEM();

                                deviceZkt = new Core.CoreZktClass();

                                connected = deviceZkt.GetConnection(
                                    deviceCom,
                                    ip,
                                    device.getPortNumber(),
                                    device.getcomPass());

                                stopwatch.Stop();

                                WriteDownloadLog(
                                    "CONNECT END: " + ip +
                                    " | Connected: " + connected +
                                    " | Time: " + stopwatch.Elapsed);

                                if (!connected)
                                {
                                    failedDevices++;

                                    int sdkError = 0;

                                    try
                                    {
                                        deviceCom.GetLastError(ref sdkError);
                                    }
                                    catch
                                    {
                                        // Error code unavailable.
                                    }

                                    SetStatusSafe(
                                        "CONNECTION FAILED: " + ip +
                                        " | SDK Error: " + sdkError);

                                    continue;
                                }

                                SetStatusSafe(
                                    "Connected: " + ip);

                                // Retrieve attendance.
                                stopwatch.Restart();

                                WriteDownloadLog(
                                    "ATTENDANCE START: " + ip);

                                ICollection<AttendenceInfo> attendance =
                                    deviceZkt.GetAttendenceLogData(
                                        deviceCom,
                                        machineNumber);

                                stopwatch.Stop();

                                int recordCount = 0;

                                if (attendance != null)
                                {
                                    foreach (AttendenceInfo record in attendance)
                                    {
                                        DateTime punchDateTime;

                                        if (!TryParseAttendanceDate(
                                            record.DateTimeRecord,
                                            out punchDateTime))
                                        {
                                            WriteDownloadLog(
                                                "INVALID ATTENDANCE DATE: " +
                                                ip + " | " +
                                                record.DateTimeRecord);

                                            continue;
                                        }

                                        // Backup mode: all attendance records.
                                        // Normal mode: selected date range.
                                        if (!clearMode)
                                        {
                                            if (punchDateTime.Date < fromDate.Date ||
                                                punchDateTime.Date > toDate.Date)
                                            {
                                                continue;
                                            }
                                        }

                                        string outputLine =
                                            record.MachineNumber + ":" +
                                            record.IndRegID.ToString().PadLeft(10, '0') +
                                            ":" +
                                            punchDateTime.ToString("yyyyMMdd") +
                                            ":" +
                                            punchDateTime.ToString("HHmmss") +
                                            ":11";

                                        writer.WriteLine(outputLine);

                                        recordCount++;
                                    }
                                }

                                writer.Flush();

                                totalRecords += recordCount;

                                successfulDevices++;

                                SetStatusSafe(
                                    "SUCCESS: " + ip +
                                    " | Records: " + recordCount +
                                    " | Retrieval: " + stopwatch.Elapsed);

                                WriteDownloadLog(
                                    "ATTENDANCE END: " + ip +
                                    " | Records: " + recordCount +
                                    " | Time: " + stopwatch.Elapsed);
                            }
                            catch (Exception ex)
                            {
                                failedDevices++;

                                SetStatusSafe(
                                    "DEVICE ERROR: " + ip +
                                    " | " + ex.Message);

                                WriteDownloadLog(
                                    "DEVICE ERROR: " + ip +
                                    " | " + ex);
                            }
                            finally
                            {
                                // Always disconnect before releasing the COM object.
                                if (connected && deviceZkt != null && deviceCom != null)
                                {
                                    try
                                    {
                                        deviceZkt.Disconnect(deviceCom);

                                        WriteDownloadLog(
                                            "DISCONNECTED: " + ip);
                                    }
                                    catch (Exception ex)
                                    {
                                        WriteDownloadLog(
                                            "DISCONNECT ERROR: " + ip +
                                            " | " + ex.Message);
                                    }
                                }

                                // Release this device's COM wrapper.
                                if (deviceCom != null &&
                                    Marshal.IsComObject(deviceCom))
                                {
                                    try
                                    {
                                        Marshal.ReleaseComObject(deviceCom);
                                    }
                                    catch (Exception ex)
                                    {
                                        WriteDownloadLog(
                                            "COM RELEASE ERROR: " +
                                            ip + " | " + ex.Message);
                                    }
                                }

                                deviceCom = null;
                                deviceZkt = null;
                            }
                        }

                        writer.Flush();

                        WriteDownloadLog(
                            "BATCH END: " + (batch + 1));

                        SetStatusSafe(
                            "Batch " + (batch + 1) + " completed.");

                        // Recovery interval between batches.
                        if (batch < totalBatches - 1)
                            Thread.Sleep(1000);
                    }
                }

                WriteDownloadLog("DOWNLOAD FINISHED");

                SetStatusSafe("--------------------------------");
                SetStatusSafe("Total Devices: " + devices.Count);
                SetStatusSafe("Successful: " + successfulDevices);
                SetStatusSafe("Failed: " + failedDevices);
                SetStatusSafe("Total Records: " + totalRecords);
                SetStatusSafe("Output: " + filePath);
                SetStatusSafe("--------------------------------");

                return failedDevices == 0 ? 0 : 1021;
            }
            catch (Exception ex)
            {
                WriteDownloadLog("FILE ERROR: " + ex);

                SetStatusSafe("FILE ERROR: " + ex.Message);

                return 1021;
            }
        }

        private void dgnBtnProcess_Click(object sender, EventArgs e)
        {
            if (_downloadRunning)
                return;

            DateTime fromDate;
            DateTime toDate;

            if (!DateTime.TryParseExact(
                txtFromDate.Text.Trim(),
                "dd/MM/yyyy",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out fromDate))
            {
                MessageBox.Show("Invalid From Date.");
                return;
            }

            if (!DateTime.TryParseExact(
                txtToDate.Text.Trim(),
                "dd/MM/yyyy",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out toDate))
            {
                MessageBox.Show("Invalid To Date.");
                return;
            }

            if (toDate < fromDate)
            {
                MessageBox.Show("To Date cannot be earlier than From Date.");
                return;
            }

            if ((toDate - fromDate).Days > 30)
            {
                MessageBox.Show("Please select a maximum 31-day date range.");
                return;
            }

            if (!string.IsNullOrWhiteSpace(txtFromTime.Text) ||
                !string.IsNullOrWhiteSpace(txtToTime.Text))
            {
                if (!DateTime.TryParseExact(
                        txtFromTime.Text.Trim(),
                        "HH:mm:ss",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.None,
                        out workFromTimePart) ||
                    !DateTime.TryParseExact(
                        txtToTime.Text.Trim(),
                        "HH:mm:ss",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.None,
                        out workToTimePart))
                {
                    MessageBox.Show("Invalid time format.");
                    return;
                }
            }

            setSelectedMachineList();

            List<MachineSelector> devices =
                new List<MachineSelector>(selectedMachineList);

            if (devices.Count == 0)
            {
                MessageBox.Show("No devices found.");
                return;
            }

            _downloadRunning = true;
            dgnBtnProcess.Enabled = false;

            bool clearMode = isClear;

            txtShowMsg.AppendText(
                Environment.NewLine + "Starting download..." +
                Environment.NewLine);

            Thread worker = new Thread(() =>
            {
                int result = 1021;

                try
                {
                    result = ProcessDevicesInBatches(
                        fromDate,
                        toDate,
                        devices,
                        clearMode);
                }
                catch (Exception ex)
                {
                    WriteDownloadLog("PROCESS ERROR: " + ex);
                    SetStatusSafe("PROCESS ERROR: " + ex.Message);
                }
                finally
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        try
                        {
                            BeginInvoke(new Action(() =>
                            {
                                _downloadRunning = false;
                                dgnBtnProcess.Enabled = true;

                                if (result == 0)
                                    setMsgInBox("\r\nDownload completed successfully.\r\n");
                                else
                                    setMsgInBox("\r\nDownload finished with errors.\r\n");
                            }));
                        }
                        catch
                        {
                            // Form may be closing.
                        }
                    }
                }
            });

            worker.IsBackground = true;
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }


        // =============================================================================


        private void txtToDate_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (txtToDate.Text.Length == 8)
            {
                String workToDate = txtToDate.Text.Substring(0, 2) + "/" + txtToDate.Text.Substring(2, 2) + "/" + txtToDate.Text.Substring(4, 4);
                txtToDate.Text = workToDate;
                dgnBtnProcess.Focus();
            }
        }

        private void txtFromDate_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (txtFromDate.Text.Length == 8)
            {
                String workFromDate = txtFromDate.Text.Substring(0, 2) + "/" + txtFromDate.Text.Substring(2, 2) + "/" + txtFromDate.Text.Substring(4, 4);
                txtFromDate.Text = workFromDate;
                txtToDate.Focus();

            }
        }

        private void txtFromDate_MouseClick(object sender, MouseEventArgs e)
        {
            txtFromDate.Text = String.Empty;
        }

        private void txtToDate_MouseClick(object sender, MouseEventArgs e)
        {
            txtToDate.Text = String.Empty;
        }

        private void txtFromDateForClear_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (txtFromDate.Text.Length == 8)
            {
                String workFromDate = txtDateForClear.Text.Substring(0, 2) + "/" + txtDateForClear.Text.Substring(2, 2) + "/" + txtDateForClear.Text.Substring(4, 4);
                txtDateForClear.Text = workFromDate;

            }
        }

        private void txtFromDateForClear_MouseClick(object sender, MouseEventArgs e)
        {
            txtDateForClear.Text = String.Empty;
        }

        private void btnClear_Click(object sender, EventArgs e)
        {
            CZKEM objZktV2 = new CZKEM(); // create object of Lib class

            if (checkBoxSelected.Checked == true)
            {
                setSelectedMachineList();

                isClear = true;
                // if any error arries 
                int errorStatus = processStart();
                if (errorStatus == 1001)
                {
                    setMsgInBox("\nPlease set the date between 30 days.");
                }
                else if (errorStatus == 1021)
                {
                    setMsgInBox("\nInternal error occurred when data registering in file.");
                }

                try
                {
                    List<MachineSelector> getMachineList = new List<MachineSelector>(); // call the array for store device info
                    getMachineList = new SetupUtility().getDeviceSetupInformation(zktFilePath, "deviceSetupInfo"); // get all device info in array

                    foreach (MachineSelector selector in selectedMachineList)
                    {
                        setMsgInBox("\nDevice Number " + selector.getMachineNumber() + " - IP: " + selector.getIpAddress());

                        if (zkt.GetConnection(objZktV2, selector.getIpAddress(), selector.getPortNumber()))
                        {
                            /*if (zkt.clearLogData(objZktV2, selector.getMachineNumber()))
                            {
                                MessageBox.Show("Device Log Clear Successfull");
                            }*/
                        }
                        else
                        {
                            setMsgInBox("\n*** Can't Clear Log Data ***\n");
                        }
                    }
                }
                catch (Exception ex)
                {
                    setMsgInBox("\n\n" + ex.Message + "\n\n");
                }
            }

        }
        private void setMsgInBox(String msg)
        {
            txtShowMsg.Text += msg;
            txtShowMsg.Invalidate();
            txtShowMsg.Update();

            txtShowMsg.Focus();
            txtShowMsg.SelectionStart = txtShowMsg.Text.Length;
        }


        private int processStart()
        {
            //setMsgInBox("\n>> -- Into Process Function -- <<\n");
            zkt = new Core.CoreZktClass(); // create object of Core class
            objZkt = new CZKEM(); // create object of Lib class
            String[] tempDateParts;
            String tempToDate;

            workFromDate = txtFromDate.Text;
            workToDate = txtToDate.Text;

            // get list of date which is in from - to date. Date range
            /* Last update 22-11-2020, 02-12-2020 */
            string[] workDates = new string[32];
            int index = 0;
            workDates[0] = (txtFromDate.Text);
            DateTime fromdt = DateTime.Parse(txtFromDate.Text);
            Console.WriteLine("=>" + fromdt);

            DateTime toDate = DateTime.Parse(txtToDate.Text);

            Console.WriteLine("=>" + toDate);


            while (!workDates[index].Equals(txtToDate.Text))
            {
                fromdt = fromdt.AddDays(1);
                workDates[index + 1] = fromdt.Date.ToString("dd/MM/yyyy"); //fromdt.Date.ToString("MM/dd/yyyy");
                index++;
                if (index > 31)
                {
                    return 1001;
                }
                Console.WriteLine("=>" + fromdt);
                //setMsgInBox("\n>> -- Make Index -- <<\n");
            }


            if (isClear)
            {
                tempDateParts = new string[1];
                tempToDate = String.Empty;
                setMsgInBox("\n>> -- Starting Backup -- <<\n");
            }
            else
            {
                tempDateParts = workToDate.Split('/');
                tempToDate = tempDateParts[0] + tempDateParts[1] + tempDateParts[2];
                setMsgInBox("\n>> -- " + workFromDate + " TO " + workToDate + " -- <<\n");
            }
            /**
            * From this part i get all device from stored file and store in a array.
            * then i traversing this array and get one by one device info.
            * then i execute 'GetAttendenceLogData(objZkt, selector.getMachineNumber())' this function for
            * get attendence.
             */
            FileStream file;
            if (isClear)
            {
                file = new FileStream($"D:\\DATA\\{DateTime.Now.ToString("ddMMyyyyhhmm")}-CL.txt", FileMode.Create, FileAccess.Write); // Make file path for store data
            }
            else
            {
                file = new FileStream($"D:\\DATA\\{tempToDate}{DateTime.Now.ToString("hhmm")}.txt", FileMode.Create, FileAccess.Write); // Make file path for store data
            }
            StreamWriter writer = new StreamWriter(file); // open file by file writer
            List<UserInfo> userList = new List<UserInfo>(); // store all user in list
                                                            //  patch machine information
                                                            //   Last update - 17-11-2020

            foreach (MachineSelector selector in selectedMachineList)
            {
                setMsgInBox("\nDevice Number " + selector.getMachineNumber() + " - IP: " + selector.getIpAddress() + " - " + selector.getAddress());
                Console.WriteLine("\nDevice Number " + selector.getMachineNumber() + " - IP: " + selector.getIpAddress() + " - " + selector.getAddress());

                // get device connection using UTP protocol
                if (zkt.GetConnection(objZkt, selector.getIpAddress(), selector.getPortNumber(), selector.getcomPass()))
                {
                    setMsgInBox("\n*** Device is connected ***\n");
                    Console.WriteLine("\n*** Device is connected ***\n");

                    ICollection<AttendenceInfo> userAttndData = new List<AttendenceInfo>();// if device connected then make a object array
                                                                                           // get attendence data from device buffer
                    userAttndData = zkt.GetAttendenceLogData(objZkt, selector.getMachineNumber());
                    //userList.AddRange(zkt.GetUserInformation(objZkt, selector.getMachineNumber())); // Last update - 17-11-2020

                    int recordCount = 0;// record counter
                    try
                    {

                        if (isClear)
                        {
                            // patch attendence data
                            foreach (AttendenceInfo machinAttendence in userAttndData)
                            {
                                String chekingData = machinAttendence.DateTimeRecord;

                                //Console.WriteLine(chekingData);

                                //105:00020001990:20191125:195420:11
                                String[] part = chekingData.Split(' '); // string like '19:54:20 2020/08/20'
                                String[] datePart = part[0].Split('/'); // '2020/08/20' to {2020,08,20}
                                String finalDateWithFormat = datePart[2] + datePart[1] + datePart[0];
                                // New Add - 10-09-2026
                                //DateTime date = new DateTime(int.Parse(datePart[2]), int.Parse(datePart[1]), int.Parse(datePart[0]));
                                //string finalDateWithFormat = date.ToString("MM-dd-yyyy");


                                String[] timePart = part[1].Split(':'); // '19:54:20' to {19,54,20}
                                String finalTimeWithFormat = timePart[0] + timePart[1] + timePart[2];
                                //String finalTimeWithFormat = part[1];

                                writer.WriteLine($"{machinAttendence.MachineNumber}:{machinAttendence.IndRegID.ToString().PadLeft(10, '0')}:{finalDateWithFormat}:{finalTimeWithFormat}:11"); // chnage in 16-11-2020
                                Console.WriteLine($"{machinAttendence.MachineNumber}:{machinAttendence.IndRegID.ToString().PadLeft(10, '0')}:{finalDateWithFormat}:{finalTimeWithFormat}:11");
                                //writer.WriteLine($"{finalDateWithFormat} {finalTimeWithFormat} {machinAttendence.IndRegID.ToString()}");
                                // last update - 17-11-2020
                                /*foreach (UserInfo user in userList)
                                {
                                    if (user.dwEnrollNumber.ToString() == machinAttendence.IndRegID)
                                    {
                                        // Write file in selected file location
                                        //writer.WriteLine($"{machinAttendence.MachineNumber}:{user.name}:{finalDateWithFormat}:{finalTimeWithFormat}:11"); // Change in 10-10-2020
                                        writer.WriteLine($"{machinAttendence.MachineNumber}:{machinAttendence.IndRegID.ToString().PadLeft(10, '0')}:{finalDateWithFormat}:{finalTimeWithFormat}:11"); // chnage in 16-11-2020
                                        //Console.WriteLine(">>>>> " + machinAttendence.MachineNumber + " >>" + user.name + " >>" + machinAttendence.IndRegID);
                                    }
                                }*/
                            }
                            setMsgInBox("\nData Backup Successful\n");
                        }
                        else
                        {
                            // patch attendence data
                            foreach (AttendenceInfo machinAttendence in userAttndData)
                            {
                                String chekingData = machinAttendence.DateTimeRecord;

                                //Console.WriteLine("Not Clear From Reg. Data: " + chekingData);


                                bool isFalse = false;
                                for (int i = 0; (i < workDates.Length) && (workDates[i] != null); i++)
                                {
                                    if (chekingData.Contains(workDates[i]))
                                    {

                                        //105:00020001990:20191125:195420:11
                                        String[] part = chekingData.Split(' '); // string like '19:54:20 2020/08/20' // 22/05/2021 07:10:19
                                        String[] datePart = part[0].Split('/'); // '2020/08/20' to {2020,08,20}
                                        //setMsgInBox($"\n{chekingData}\n");
                                        String finalDateWithFormat = datePart[2] + datePart[1] + datePart[0];
                                        // New Add - 10-09-2026
                                        //DateTime date = new DateTime(int.Parse(datePart[2]), int.Parse(datePart[1]), int.Parse(datePart[0]));
                                        //string finalDateWithFormat = date.ToString("MM-dd-yyyy");
                                        String[] timePart = part[1].Split(':'); // '19:54:20' to {19,54,20}
                                        String finalTimeWithFormat = timePart[0] + timePart[1] + timePart[2];
                                        //String finalTimeWithFormat = part[1];

                                        //Console.WriteLine("Timewise-Process: " + workToTimePart + "," + workFromTimePart);
                                        // else if ((workFromTime == String.Empty) && (workToTime == String.Empty))
                                        //{
                                        Console.WriteLine("Datewise-Process: " + finalDateWithFormat + "-" + finalTimeWithFormat);
                                        writer.WriteLine($"{machinAttendence.MachineNumber}:{machinAttendence.IndRegID.ToString().PadLeft(10, '0')}:{finalDateWithFormat}:{finalTimeWithFormat}:11"); // chnage in 16-11-2020
                                        //writer.WriteLine($"{finalDateWithFormat} {finalTimeWithFormat} {machinAttendence.IndRegID.ToString()}");
                                        recordCount++;
                                        // }
                                        // setMsgInBox($"{machinAttendence.MachineNumber}:{machinAttendence.IndRegID.ToString().PadLeft(10, '0')}:{finalDateWithFormat}:{finalTimeWithFormat}:11");
                                        // last update - 17-11-2020
                                        /*foreach (UserInfo user in userList)
                                        {
                                            if (user.dwEnrollNumber.ToString() == machinAttendence.IndRegID)
                                            {
                                                // Write file in selected file location
                                                //writer.WriteLine($"{machinAttendence.MachineNumber}:{user.name}:{finalDateWithFormat}:{finalTimeWithFormat}:11"); // Change in 10-10-2020
                                                writer.WriteLine($"{machinAttendence.MachineNumber}:{machinAttendence.IndRegID.ToString().PadLeft(10, '0')}:{finalDateWithFormat}:{finalTimeWithFormat}:11"); // chnage in 16-11-2020                                                                                                                                                         //writer.WriteLine(">>>>> " + machinAttendence.MachineNumber + " >>" + user.name + " >>" + machinAttendence.IndRegID.ToString().PadLeft(10,'0') +" >> "+machinAttendence.DateOnlyRecord);
                                                Console.WriteLine(">>>>> " + machinAttendence.MachineNumber + " >>" + user.name + " >>" + machinAttendence.IndRegID);
                                            }
                                        }*/


                                    }
                                    else
                                    {
                                        isFalse = true;
                                    }
                                }

                                if (isFalse)
                                {
                                    continue;
                                }
                            }
                            setMsgInBox("\nProcess: " + recordCount + " Data\n");
                        }
                    }
                    catch (Exception ex)
                    {
                        setMsgInBox(ex.Message);
                        Console.WriteLine("Into-Process: " + ex.Message);
                        setMsgInBox(ex.ToString());
                        setMsgInBox(GetLineNumber(ex).ToString());
                        return 1021;
                    }
                }
                else
                {
                    setMsgInBox("\n*** Device is disconnected ***\n");
                }
            }

            writer.Close();
            file.Close();

            txtShowMsg.Invalidate();
            txtShowMsg.Update();

            txtShowMsg.Focus();
            txtShowMsg.SelectionStart = txtShowMsg.Text.Length;

            if (!isClear)
            {
                MessageBox.Show("Please Check In D:\\DATA\\" + tempToDate + DateTime.Now.ToString("hhmm"));
            }

            txtShowMsg.Text += ("\n>> -- Done -- <<\n");
            return 0;
        }

        private void btnProcessRTA_Click(object sender, EventArgs e)
        {
            setMsgInBox("\n>> -- Starting Download From RTA -- <<\n\n");
            Process process = Process.Start("RTA600.exe");
            process.WaitForExit();

            /*
            string logPath = System.IO.Path.Combine(Environment.CurrentDirectory, "log.txt");
            StreamReader reader = new StreamReader(logPath);
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if(line.Contains("Open COM Port Success"))
                {
                    setMsgInBox("\n");
                }
                setMsgInBox(line + "\n");
            }
            reader.Close();
            */
            setMsgInBox("\n>> -- Downloaded -- <<\n");
        }

        // find the range of date
        private List<String> findDateRange(String fromDate, String toDate)
        {
            List<String> dateList = new List<String>();
            dateList.Add(fromDate);
            dateList.Add(toDate);

            DateTime fromdt = DateTime.Parse(fromDate);
            DateTime todt = DateTime.Parse(toDate);

            for (DateTime dt = fromdt; dt < todt; dt.AddDays(1))
            {
                Console.WriteLine(dt.ToString("dd/MM/yyyy"));
                dateList.Add(dt.ToString("dd/MM/yyyy"));
            }

            return dateList;
        }

        private void checkBox1_Click(object sender, EventArgs e)
        {
            if (isDeselectAll.Checked)
            {
                isSelectAll.Checked = false;

                for (int i = 0; i < box.Length; i++)
                {
                    box[i].Checked = false;
                }
            }
        }

        private void setSelectedMachineList()
        {
            selectedMachineList.Clear();

            for (int i = 0; i < box.Length; i++)
            {
                if (box[i].Checked && (!isDeselectAll.Checked))
                {
                    foreach (MachineSelector s in getMachineList)
                    {
                        if (s.getIpAddress() == box[i].Name)
                        {
                            selectedMachineList.Add(s);
                        }
                    }
                }
            }

            if (selectedMachineList.Count == 0)
            {
                selectedMachineList = getMachineList;
                viewMachineList();
            }


            foreach (MachineSelector r in selectedMachineList)
            {
                Console.WriteLine(">> " + r.getIpAddress());
            }
            Console.WriteLine(selectedMachineList.Count);
        }

        private void viewMachineList()
        {
            tablePan.Controls.Clear();
            getMachineList = new SetupUtility().getDeviceSetupInformation(zktFilePath, "deviceSetupInfo"); // get all device info in array
            box = new CheckBox[getMachineList.Count];
            int i = 0;
            int deviceCount = 1;
            foreach (MachineSelector selector in getMachineList)
            {
                box[i] = new CheckBox();
                box[i].AutoSize = true;
                box[i].Cursor = System.Windows.Forms.Cursors.Hand;
                //box[i].BackColor = System.Drawing.Color.LightSkyBlue;
                box[i].Location = new System.Drawing.Point(5, i * 25);
                box[i].Name = selector.getIpAddress();
                box[i].Size = new System.Drawing.Size(80, 17);
                box[i].Padding = new System.Windows.Forms.Padding(10, 0, 10, 0);
                box[i].Font = new Font(FontFamily.GenericMonospace, 9f);
                //box[i].ForeColor = Color.DarkMagenta;
                box[i].Text = deviceCount.ToString().PadLeft(2) + " | " + selector.getIpAddress() + " - " + selector.getAddress() + " - " + selector.getMachineNumber();
                box[i].UseVisualStyleBackColor = false;
                box[i].TextAlign = ContentAlignment.MiddleLeft;
                box[i].CheckAlign = ContentAlignment.MiddleLeft;
                tablePan.Controls.Add(box[i]);
                i++;
                deviceCount++;
            }
        }


        private void tablePan_MouseEnter(object sender, EventArgs e)
        {
            isDeselectAll.Checked = false;
        }

        private void WindowFrom_FormClosing(object sender, FormClosingEventArgs e)
        {
            string logPath = System.IO.Path.Combine(Environment.CurrentDirectory, "log.txt");
            File.Delete(logPath);
        }

        private void isSelectAll_Click(object sender, EventArgs e)
        {
            if (isSelectAll.Checked)
            {
                isDeselectAll.Checked = false;

                for (int i = 0; i < box.Length; i++)
                {
                    box[i].Checked = true;
                }
            }
        }

        private void menuFileAddDevice_Click(object sender, EventArgs e)
        {
            AddDevice addDevice = new AddDevice(zktFilePath);
            addDevice.Show();
        }

        private int GetLineNumber(Exception ex)
        {

            const string lineSearch = ":line ";
            var index = ex.StackTrace.LastIndexOf(lineSearch);
            int ln = 0;
            if (index != -1)
            {


                var lineNumberText = ex.StackTrace.Substring(index + lineSearch.Length);
                string lnum = System.Text.RegularExpressions.Regex.Match(lineNumberText, @"\d+").Value;
                int.TryParse(lnum, out ln);

            }
            return ln;
        }

    }
}