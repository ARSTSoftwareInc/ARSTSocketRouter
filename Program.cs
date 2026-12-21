using ARSTLib;
using Fleck;
using Newtonsoft.Json.Linq;
using StackExchange.Redis;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Remoting.Messaging;
using System.Security.Permissions;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.UI.WebControls;

namespace protocolServer
{
    internal class Program
    {   
        public static ARSTLogAPI ARSTLog = new ARSTLogAPI();
        public static aConfg config1 = new aConfg();

        static string ver = "0.3.2", mainUrl = "", serverUrl = "", sshModeAccessKey = "", bannedCommandsForSSHMode = "sudo;disable;shutdown;reboot;stop;rstart;shut";
        public static int port = 0, aliveTimeSeconds = 0;
        static bool isNoBoot = false, sshModeEnabled = true;

        static void Main(string[] args)
        {
            Console.WriteLine($"======= TCP-UDP Routing Protocol host v{ver} =======\nby ARST mechanic studio Inc, (C) 2026\n\n");

            try
            {
                Console.WriteLine("Protocol server process pre-initializing...");

                string logDir = "/var/tmp/protocolServer-log/";
                string confPath = "/etc/protocolServer/config.ini";

                if (args.Length == 0) Console.WriteLine("\n*** command line arguments list empty ***\n");
                else
                {
                    string argsStr = arrayToLine(args, " ");
                    Console.WriteLine($"Target args: {argsStr}\n\n");

                    switch(args[0])
                    {
                        case "help":
                            isNoBoot = true;
                            Console.WriteLine("Command line help.\n\nhelp - write help command line list;\nstop - shutdown host and service;\nreconf - selection reconfiguring:\n--showAll - showing all configuration;\nrstart - restarting main server host;\nlog - write log in to console.");
                            break;
                        case "log":
                            isNoBoot = true;
                            string log = logDir + "log.txt";
                            string log_err = logDir + "log_err.txt";

                            Console.WriteLine($"Checking log... [log='{log}']");
                            if (!File.Exists(log)) throw new Exception("No log file on target directory: " + log);
                            Console.WriteLine("Reading log...");
                            string[] logDataArray = File.ReadAllLines(log, Encoding.UTF8);
                            Console.WriteLine("Writing log...");
                            Console.WriteLine($"\n***\n\n");
                            for (int i = 0; i < logDataArray.Length; i++)
                            {
                                if (logDataArray[i].Contains("WARNING")) Console.ForegroundColor = ConsoleColor.Yellow;
                                Console.WriteLine(logDataArray[i]);
                                Console.ForegroundColor = ConsoleColor.White;
                            }
                            Console.WriteLine("\n***\n");
                            Console.WriteLine($"Checking error log... [log_err='{log_err}']");
                            if (File.Exists(log_err))
                            {
                                string[] errLogDataArray = File.ReadAllLines(log_err, Encoding.UTF8);
                                Console.WriteLine("Writing error log...");
                                Console.WriteLine($"\n~~~\n\n");
                                for (int i = 0; i < errLogDataArray.Length; i++)
                                {
                                    if (errLogDataArray[i].Contains("WARNING")) Console.ForegroundColor = ConsoleColor.Yellow;
                                    else if (errLogDataArray[i].Contains("ERROR")) Console.ForegroundColor = ConsoleColor.Red;

                                    Console.WriteLine(errLogDataArray[i]);
                                    Console.ForegroundColor = ConsoleColor.White;
                                }
                                Console.WriteLine("\n~~~\n");

                                if (isYN("Delete error log?"))
                                {
                                    if (!rootCheck()) throw new Exception("To execute this operation required root permission!");
                                    Console.WriteLine("Deleting error log...");
                                    File.Delete(log_err);
                                }
                            }
                            else Console.WriteLine("Error log not founded.");
                            break;
                        case "rstart":
                            isNoBoot = true;
                            if (!rootCheck()) throw new Exception("To execute this operation required root permission!");
                            restartHost();
                            break;
                        case "stop":
                            isNoBoot = true;
                            if (!rootCheck()) throw new Exception("To execute this operation required root permission!");
                            stopHost();
                            break;
                        case "reconf":
                            isNoBoot = true;
                            Console.WriteLine("*** Reconfiguration mode started ***\n");
                            string parameter = "";

                            try 
                            { 
                                parameter = args[1];
                                if (parameter == "") throw new Exception();
                            } 
                            catch(Exception) { throw new Exception("No parameter entered."); }

                            if (parameter.Contains("--"))
                            {
                                if (parameter == "--showAll")
                                {
                                    Console.WriteLine("Showing all current configuration data...");
                                    Console.WriteLine($"\n---\n{File.ReadAllText(confPath, Encoding.UTF8)}\n---\n");
                                }
                                else throw new Exception("Invalid reconfiguring parameter: " + parameter);
                            }
                            else
                            {
                                string data = args[2];
                                Console.WriteLine($"Data to reconfiguring entered. [parameter='{parameter}', data='{data}']");
                                Console.WriteLine($"Appling... [confPath='{confPath}']");
                                if (!rootCheck()) throw new Exception("To execute this operation required root permission!");
                                config1.write(parameter, data, confPath);
                                Console.WriteLine("Reconfiguring done.");
                                if (isYN("Restart server?")) restartHost();
                                else Console.WriteLine("Restart canceled.");
                            }
                            break;
                        default: throw new Exception("Invalid argument!(Type 'help' for helping about commands)");
                    }

                    Console.WriteLine("\nOperation done.");
                }

                if(!isNoBoot)
                {
                    Console.WriteLine($"Log files directory verifying... [logDir='{logDir}']");
                    if (!Directory.Exists(logDir))
                    {
                        Console.WriteLine("Creating directory: " + logDir);
                        Directory.CreateDirectory(logDir);
                    }

                    Console.WriteLine("Log system initializing...");
                    string log = logDir + "log.txt";
                    //if (File.Exists(log)) File.Delete(log);
                    ARSTLog.init(log, "ARST PServer");
                    ARSTLog.autoApplyToFile = true;
                    ARSTLog.info("Pre initiaizing phase 1 complete!");
                    ARSTLog.info($"Configuration system initializing... [confPath='{confPath}']");
                    config1.init(confPath);
                    ARSTLog.info("Configuration initialized!");
                    if (!rootCheck()) throw new Exception("Server process must be runned in root!");
                }
            }
            catch(Exception ex) 
            {
                error(ex.Message, "SYS_PRE_INITIALIZE_FAIL", true);
            }

            if (!isNoBoot)
            {
                try
                {
                    ARSTLog.info("System initializing...");
                    ARSTLog.info("Attaching config...");
                    
                    try
                    {
                        string tdFile = config1.read("tdFile");
                        ARSTLog.info("Pending main tunnel URL with tunnel data file: " + tdFile);
                        if (File.Exists(tdFile)) mainUrl = File.ReadAllText(tdFile, Encoding.UTF8);
                        else mainUrl = "NO_TARGET_URL_ACTIVE";
                    }
                    catch(Exception)
                    {
                        ARSTLog.warn("Tunnel disabled: tdFile path not exists.");
                        mainUrl = "NO_TARGET_URL_ACTIVE";
                    }

                    try { bannedCommandsForSSHMode = config1.read("bannedCommandsForSSHMode"); }
                    catch(Exception ex1) { ARSTLog.warn("Banned commands string exception: " + ex1.Message); }

                    serverUrl = config1.read("serverUrl");
                    port = Convert.ToInt32(config1.read("port"));
                    aliveTimeSeconds = Convert.ToInt32(config1.read("aliveTimeSeconds"));
                    sshModeEnabled = Convert.ToBoolean(config1.read("sshModeEnabled"));
                    sshModeAccessKey = config1.read("sshModeAccessKey");

                    ARSTLog.addToLog($"\n\n========\nport={port}\nmainUrl={mainUrl}\nserveUrl={serverUrl}\naliveTimeSeconds={aliveTimeSeconds}\nsshModeEnabled={sshModeEnabled}\n========\n\n", false);
                    
                    ARSTLog.addToLog($"--- Banned for SSH mode ---\n{arrayToLine(bannedCommandsForSSHMode.Split(';'), "\n")}\n---------------------------\n");
                    ARSTLog.info("Initializing redis database connection...");
                    RedisClient.Init();
                    ARSTLog.info("Initializing complete!\n\n");

                    start();
                }
                catch (Exception ex)
                {
                    error(ex.Message, "SYS_INITIALIZE_FAIL", true);
                }
            }
            else Environment.Exit(0);
        }

        static string arrayToLine(string[] array, string separator)
        {
            string str = "";
            for (int i = 0; i < array.Length; i++) str += separator + array[i];
            if (str.StartsWith(separator)) str = str.Remove(0, 1);
            return str;
        }

        static void restartHost()
        {
            try
            {
                Console.WriteLine("Initiated host restart...");
                Process.Start("systemctl", "restart pserver");
            }
            catch(Exception ex)
            {
                throw new Exception("Restart protocol server host process failed: " + ex.Message);
            }
        }

        static void stopHost()
        {
            try
            {
                Console.WriteLine("Initiated host stop...");
                Process.Start("systemctl", "stop pserver");
            }
            catch (Exception ex)
            {
                throw new Exception("Restart protocol server host process failed: " + ex.Message);
            }
        }

        static bool isYN(string text)
        {
            Console.WriteLine($"\n{text} [y/n] ");
            if (Console.ReadLine() == "y") return true;
            return false;
        }

        static bool rootCheck()
        {
            ARSTLog.info("Verifying target permission...");
            int pid = Process.GetCurrentProcess().Id;
            string uid = GetProcessUid(pid);
            string userName = GetUserNameByUid(uid);
            ARSTLog.info($"Process started at user(pid:{pid},uid:{uid}): {userName}");
            return Convert.ToInt32(uid) == 0;
        }

        static string GetProcessUid(int pid)
        {
            string statusPath = $"/proc/{pid}/status";
            foreach (string line in File.ReadLines(statusPath))
            {
                if (line.StartsWith("Uid:"))
                {
                    var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2) return parts[1]; // real UID
                }
            }

            return null;
        }

        static string GetUserNameByUid(string uid)
        {
            if (string.IsNullOrEmpty(uid) || !File.Exists("/etc/passwd")) return uid;
            foreach (string line in File.ReadLines("/etc/passwd"))
            {
                var fields = line.Split(':');
                if (fields.Length >= 3 && fields[2] == uid) return fields[0];
            }

            return uid;
        }

        static void start()
        {
            try
            {
                ARSTLog.info("Starting WebSocket server...");

                var server = new WebSocketServer(serverUrl + ":" + port);
                server.Start(socket =>
                {
                    socket.OnOpen = () => { ARSTLog.info($"New device connected. [client='{socket.ConnectionInfo.Id.ToString()}']"); };
                    socket.OnMessage = message => { handleMessage(socket, message); };
                    socket.OnClose = () => { RedisClient.RemoveDevice(socket); };
                });

                ARSTLog.info("Server started successful!\n");
                while (true) Thread.Sleep(1000);
            }
            catch(Exception ex)
            {
                error(ex.Message, "SERVER_START_ERROR", true);
            }
        }

        public static void socketStatus(string text, string code, IWebSocketConnection socketConnection)
        {
            socketConnection.Send($"STATUS_{code}:{text}");
            if(code.Contains("INVALID") || code.Contains("DENIED")) ARSTLog.warn($"Socket status for connection '{socketConnection.ConnectionInfo.Id.ToString()}' --- STATUS_{code}: {text}");
            else ARSTLog.info($"Socket status for connection '{socketConnection.ConnectionInfo.Id.ToString()}' --- STATUS_{code}:{text}");
        }

        static bool checkForBanned(string command)
        {
            string[] bannedArray = bannedCommandsForSSHMode.Split(';');
            for(int i = 0; i < bannedArray.Length; i++)
            {
                Console.WriteLine($"Check for banned command({command}): {bannedArray[i]}");
                if (command.Contains(bannedArray[i]))
                {
                    Console.WriteLine("Banned detected: " + bannedArray[i]);
                    return true;
                }
            }

            Console.WriteLine("No banned detected.");
            return false;
        }

        static void handleMessage(IWebSocketConnection socketConnection, string message)
        {
            try
            {
                Console.WriteLine("\n");
                if(message.Length < 201) ARSTLog.info($"Message handled! [client='{socketConnection.ConnectionInfo.Id.ToString()}', message='{message}']");
                else ARSTLog.info($"Message handled! [client='{socketConnection.ConnectionInfo.Id.ToString()}', messageLength={message.Length}]");

                JObject cmd;
                try { cmd = JObject.Parse(message); }
                catch(Exception ex)
                {
                    socketStatus(ex.Message, "INVALID_JSON", socketConnection);
                    return; 
                }

                string type = (string)cmd["type"];
                ARSTLog.info("Current message type: " + type);

                switch (type)
                {
                    case "INIT":
                        if (cmd["name"] == null ^ cmd["accessKey"] == null)
                        {
                            socketStatus("Missing fields.", "INVALID_INIT_REQUEST", socketConnection);
                            return;
                        }

                        RedisClient.RegisterDevice(socketConnection, (string)cmd["name"], (string)cmd["accessKey"]);
                        break;
                    case "SESSION_START":
                        if (cmd["name"] == null ^ cmd["to"] == null ^ cmd["accessKey"] == null ^ cmd["payload"] == null)
                        {
                            socketStatus("Missing fields.", "INVALID_SESSION_START_REQUEST", socketConnection);
                            return;
                        }

                        ARSTLog.info("Verifying session mode...");
                        string sessionMode = "";
                        if (cmd["mode"] != null)
                        {
                            string mode = (string)cmd["mode"];
                            if (mode != "")
                            {
                                string[] modes = { "SHORT_S", "SSH_S" };

                                for (int i = 0; i < modes.Length; i++)
                                {
                                    string mode1 = modes[i];
                                    if (mode == mode1)
                                    {
                                        sessionMode = mode;
                                        break;
                                    }
                                }
                            }
                        }

                        ARSTLog.info("Target session mode: " + sessionMode);
                        if (sessionMode == "" || sessionMode == "SHORT_S") RedisClient.StartSession(socketConnection, (string)cmd["name"], (string)cmd["to"], (string)cmd["accessKey"], (string)cmd["payload"]);
                        else if (sessionMode == "SSH_S")
                        {
                            if (sshModeEnabled)
                            {
                                string user = (string)cmd["name"];
                                string accessKey = (string)cmd["accessKey"];
                                string command = (string)cmd["payload"];

                                ARSTLog.info($"Initiating SSH mode session... [socketConnection='{socketConnection.ConnectionInfo.Id}', user='{user}']");
                                socketStatus($"Processing SSH mode request to user '{user}' ...", "OPERATION_EXEC", socketConnection);

                                ARSTLog.info($"Verifying security key... [accessKey='{accessKey}', sshModeAccessKey='{sshModeAccessKey}']");
                                if (accessKey != sshModeAccessKey)
                                {
                                    socketStatus($"Invalid ssh mode access key('{accessKey}').", "ACCESS_DENIED", socketConnection);
                                    return;
                                }

                                try
                                {
                                    socketStatus($"Processing command('{command}')...", "OPERATION_EXEC", socketConnection);

                                    if (checkForBanned(command))
                                    {
                                        socketStatus($"Unsafe command!", "ACCESS_DENIED", socketConnection);
                                        return;
                                    }

                                    string prog = "", args = "";
                                    string[] data = command.Split(' ');
                                    prog = data[0];
                                    ARSTLog.info($"Parsing command... [data[0]='{data[0]}', data.Length={data.Length}]");
                                    if (data.Length > 1) args = command.Remove(0, prog.Length + 1);

                                    ARSTLog.info($"Attached command data. [program='{prog}', args='{args}']");

                                    Process process = new Process();
                                    process.StartInfo.FileName = prog;
                                    process.StartInfo.Arguments = args;
                                    process.StartInfo.UseShellExecute = false;
                                    process.StartInfo.StandardErrorEncoding = Encoding.ASCII;
                                    process.StartInfo.RedirectStandardOutput = true;
                                    process.StartInfo.RedirectStandardError = true;
                                    ARSTLog.info($"Starting command... [program='{prog}', args='{args}']");
                                    process.Start();

                                    string output = process.StandardOutput.ReadToEnd();
                                    process.WaitForExit();

                                    int chunkSize = 4000;
                                    string part = "";
                                    for (int i = 0; i < output.Length; i += chunkSize) part = output.Substring(i, Math.Min(chunkSize, output.Length - i));

                                    socketStatus($"Data from '{prog}': {part}", "OPERATION_SUCCESS", socketConnection);
                                }
                                catch (Exception ex)
                                {
                                    socketStatus(ex.Message, "INVALID_SSH_MODE_REMOTE_COMMAND", socketConnection);
                                }
                            }
                            else socketStatus("SSH mode disabled on target host!", "ACCESS_DENIED", socketConnection);
                        }
                        break;
                    case "CONN_STOP":
                        RedisClient.RemoveDevice(socketConnection);
                        break;
                    case "KEEP_ME_ALIVE":
                        string name = (string)cmd["name"];
                        if (string.IsNullOrWhiteSpace(name))
                        {
                            socketStatus("Empty device name.", "INVALID_KEEP_REQUEST_NAME", socketConnection);
                            return;
                        }

                        RedisClient.db.StringSet($"device:{name}:conn", socketConnection.ConnectionInfo.Id.ToString(), TimeSpan.FromSeconds(aliveTimeSeconds));
                        socketStatus($"{aliveTimeSeconds}", "YOU_CONNECTED", socketConnection);
                        break;
                    default:
                        socketStatus($"Target type not exists on system resolver('{type}':{type.Length}).", "INVALID_MODE_TYPE", socketConnection);
                        break;
                }
            }
            catch (Exception ex)
            {
                error(ex.Message, "HANDLE_MESSAGE_ERROR");
            }
        }

        public static void error(string errText, string errCode, bool isCritic = false)
        {
            if (isCritic)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                if(isNoBoot)
                {
                    Console.WriteLine($"Internal critic error::{errCode}: {errText}");
                    Console.ForegroundColor = ConsoleColor.White;
                }
                else
                {
                    ARSTLog.error($"Internal critic error::{errCode}: {errText}");
                    Console.ForegroundColor = ConsoleColor.White;
                    ARSTLog.warn("Server process criticaly shutdowned.");
                }

                Environment.Exit(1);
            }
            else ARSTLog.warn($"Exception::{errCode}: {errText}");
        }
    }
}