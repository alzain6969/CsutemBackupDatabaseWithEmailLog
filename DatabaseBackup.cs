using System;
using System.Configuration;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Mail;
using System.ServiceProcess;
using System.Threading;

namespace CsutemBackupDatabase
{
    public partial class DatabaseBackup : ServiceBase
    {
        private string BackupFolder;
        private string ConnectionString;
        private string LogFolder;
        private string SendFrom;
        private string SendTo;
        private string Subject;
        private string Body;
        private string username;
        private string Password;
        private string smtpClients;
        private Timer backupTimer;
        private int NumKeepBackFiles;
        public DatabaseBackup()
        {
            InitializeComponent();

            BackupFolder = ConfigurationManager.AppSettings["BackupFolder"];
            ConnectionString = ConfigurationManager.AppSettings["ConnectionString"];
            LogFolder = ConfigurationManager.AppSettings["LogFolder"];
            SendFrom = ConfigurationManager.AppSettings["SendFrom"];
            SendTo = ConfigurationManager.AppSettings["SendTo"];
            Subject = ConfigurationManager.AppSettings["Subject"];
            username = ConfigurationManager.AppSettings["username"];
            Password = ConfigurationManager.AppSettings["Password"];
            smtpClients = ConfigurationManager.AppSettings["smtpClients"];
            Body = ConfigurationManager.AppSettings["Body"];
            NumKeepBackFiles = Convert.ToInt32(ConfigurationManager.AppSettings["NumKeepBackFiles"]);

            

            if (string.IsNullOrWhiteSpace(BackupFolder))
            {
                BackupFolder = @"D:\DatabaseBackups";
                Log($"تحذير: مجلد النسخ الاحتياطي غير موجود في الإعدادات، سيتم استخدام المسار الافتراضي: {BackupFolder}");
            }

            if (string.IsNullOrWhiteSpace(LogFolder))
            {
                LogFolder = @"D:\Databasebackups\Log";
                Log($"تحذير: مجلد السجلات غير موجود في الإعدادات، سيتم استخدام المسار الافتراضي: {LogFolder}");
            }

            if (string.IsNullOrEmpty(ConnectionString.ToString()))
            {
                ConnectionString = "Server=.;Database=master;Trusted_Connection=True;";
                Log($"تحذير: لم يتم تحديد سلسلة الاتصال، سيتم استخدام الإعداد الافتراضي: {ConnectionString}");
            }

            if (string.IsNullOrEmpty(Subject))
            {
                Subject = "Error in Backup Service";
                Log($"تحذير: عنوان البريد غير محدد، سيتم استخدام القيمة الافتراضية: {Subject}");
            }

            if (string.IsNullOrEmpty(Body))
            {
                Body = "An error occurred during backup";
                Log($"تحذير: محتوى الرسالة غير محدد، سيتم استخدام النص الافتراضي");
            }

            if (string.IsNullOrEmpty(smtpClients))
            {
                smtpClients = "smtp.sendgrid.net";
                Log($"تحذير: خادم SMTP غير محدد، سيتم استخدام القيمة الافتراضية: {smtpClients}");
            }

            if (string.IsNullOrEmpty(username))
            {
                username = "apikey";
                Log($"تحذير: اسم المستخدم غير محدد، سيتم استخدام القيمة الافتراضية: {username}");
            }
            Directory.CreateDirectory(BackupFolder);
            Directory.CreateDirectory(LogFolder);
        }


        private void PerformBackup()
        {
            string backupFile = Path.Combine(BackupFolder, "backup_" + DateTime.Now.ToString("yyyy MM dd_HH mm ss") + ".bak");

            using (SqlConnection connection = new SqlConnection(ConnectionString))
            {
                connection.Open();
                string Query = $@"BACKUP DATABASE [{connection.Database}] TO DISK = '{backupFile}'   WITH INIT;";

                using (SqlCommand command = new SqlCommand(Query, connection))
                {
                    try
                    {
                        command.ExecuteNonQuery();
                        Log($"تم إنشاء نسخة احتياطية بنجاح: {backupFile}");
                        SendErrorEmail($"تم إنشاء نسخة احتياطية بنجاح: {backupFile}");
                    }
                    catch (Exception ex)
                    {
                        Log("خطأ أثناء إنشاء النسخة الاحتياطية: " + ex.Message);
                    }

                }

            }

        }

        private void SendErrorEmail(string errorMessage)
        {
            try
            {
                // =========================
                // إجبار TLS 1.2
                // =========================
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

                MailMessage mailMessage = new MailMessage();
                mailMessage.From = new MailAddress(SendFrom);
                mailMessage.To.Add(SendTo);
                mailMessage.Subject = Subject;
                mailMessage.Body = Body + errorMessage;

                SmtpClient smtpClient = new SmtpClient(smtpClients, 587);

                smtpClient.Credentials = new NetworkCredential(username, Password);
                smtpClient.EnableSsl = true;

                smtpClient.Send(mailMessage);
            }
            catch (Exception ex)
            {
                Log("خطأ أثناء إرسال البريد الإلكتروني: " + ex.ToString());
            }
        }

        public void DoBackup()
        {
            try
            {
                PerformBackup();
                CleanOldBackups(BackupFolder);



                //throw new Exception("sumited the datatbase backup");
            }
            catch (Exception ex)
            {
                SendErrorEmail("فشل تنفيذ النسخ الاحتياطي: \n" + ex.Message);
                Log("فشل تنفيذ النسخ الاحتياطي: " + ex.Message);
            }
        }

        private void Log(string message)
        {
            string logepath = Path.Combine(LogFolder, "Log.txt");
            string logMessage = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}";
            File.AppendAllText(logepath, logMessage + Environment.NewLine);

            if (Environment.UserInteractive)
            {
                Console.WriteLine(logMessage);
            }
        }

        private void CleanOldBackups(string backupdi)
        {

            var files = new DirectoryInfo(backupdi).GetFiles("*.bak").OrderByDescending(f => f.LastWriteTime).ToList();

            if (files.Count > NumKeepBackFiles)
            {
                foreach (var file in files.Skip(NumKeepBackFiles))
                {
                    try
                    {
                        file.Delete();
                        Log($"تم حذف نسخة احتياطية قديمة: {file.Name}");
                    }
                    catch (Exception ex)
                    {
                        Log($"خطأ أثناء حذف الملف {file.Name}: {ex.Message}");
                    }
                }
            }
        }
        protected override void OnStart(string[] args)
        {
            Log("تم تشغيل الخدمة...");
            DoBackup(); // التنفيذ مرة واحدة - الجدولة عبر Task Scheduler


        }

        protected override void OnStop()
        {
            Log("تم إيقاف الخدمة...");
            //backupTimer.Dispose();

        }


        public void runInConseole()
        {
            if (Environment.UserInteractive)
            {
                Console.WriteLine("تم تشغيل الخدمة في وضع الكونسول");
                OnStart(null);
                Console.WriteLine("اضغط Enter لإيقاف الخدمة...");
                Console.ReadLine();
                OnStop();
            }
        }
    }
}
