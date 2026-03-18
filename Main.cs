using Game_Caro;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Net;
using System.Net.Sockets;

namespace Game_Caro
{
    public partial class Main : Form
    {
        #region Properties
        ChessBoardManager ChessBoard;

        SocketManager socket;
        #endregion
        public Main()
        {
            InitializeComponent();

            Control.CheckForIllegalCrossThreadCalls = false;

            ChessBoard = new ChessBoardManager(pnlChessBoard, txbPlayerName, pctbMark);
            ChessBoard.EndedGame += ChessBoard_EndedGame;
            ChessBoard.PlayerMarked += ChessBoard_PlayerMarked;

            prcbCoolDown.Step = Cons.COOL_DOWN_STEP;
            prcbCoolDown.Maximum = Cons.COOL_DOWN_TIME;
            prcbCoolDown.Value = 0;

            tmCoolDown.Interval = Cons.COOL_DOWN_INTERVAL;

            socket = new SocketManager();

            NewGame();
            
            StartLANDiscovery();
        }

        private void StartLANDiscovery()
        {
            Thread listenThread = new Thread(() =>
            {
                System.Net.Sockets.UdpClient udpListener = null;
                try
                {
                    udpListener = new System.Net.Sockets.UdpClient();
                    udpListener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    udpListener.Client.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Any, 9998));
                    System.Net.IPEndPoint groupEP = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 9998);
                    
                    while (true)
                    {
                        byte[] bytes = udpListener.Receive(ref groupEP);
                        string message = Encoding.ASCII.GetString(bytes, 0, bytes.Length);
                        if (message.StartsWith("CARO_SERVER:"))
                        {
                            string ip = message.Replace("CARO_SERVER:", "");
                            this.Invoke((MethodInvoker)(() =>
                            {
                                if (!txbIP.Items.Contains(ip))
                                {
                                    txbIP.Items.Add(ip);
                                }
                            }));
                        }
                    }
                }
                catch { }
                finally { if (udpListener != null) udpListener.Close(); }
            });
            listenThread.IsBackground = true;
            listenThread.Start();

            Thread broadcastThread = new Thread(() =>
            {
                System.Net.Sockets.UdpClient udpBroadcaster = new System.Net.Sockets.UdpClient();
                System.Net.IPEndPoint groupEP = new System.Net.IPEndPoint(System.Net.IPAddress.Broadcast, 9998);
                try
                {
                    while (true)
                    {
                        string localIP = socket.GetLocalIPv4(System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211);
                        if (string.IsNullOrEmpty(localIP)) localIP = socket.GetLocalIPv4(System.Net.NetworkInformation.NetworkInterfaceType.Ethernet);
                        
                        if (!string.IsNullOrEmpty(localIP))
                        {
                            byte[] sendBytes = Encoding.ASCII.GetBytes("CARO_SERVER:" + localIP);
                            udpBroadcaster.Send(sendBytes, sendBytes.Length, groupEP);
                        }
                        Thread.Sleep(3000);
                    }
                }
                catch { }
            });
            broadcastThread.IsBackground = true;
            broadcastThread.Start();
        }

        #region Methods

        void EndGame()
        {
            tmCoolDown.Stop();
            pnlChessBoard.Enabled = false;
            undoToolStripMenuItem.Enabled = false;
            //MessageBox.Show("Kết thúc");
        }

        void NewGame()
        {
            prcbCoolDown.Value = 0;
            tmCoolDown.Stop();
            undoToolStripMenuItem.Enabled = true;
            ChessBoard.DrawChessBoard();
        }

        void Quit()
        {
            Application.Exit();
        }

        void Undo()
        {
            ChessBoard.Undo();
            prcbCoolDown.Value = 0;
        }

        void ChessBoard_PlayerMarked(object sender, ButtonClickEvent e)
        {
            tmCoolDown.Start();
            pnlChessBoard.Enabled = false;
            prcbCoolDown.Value = 0;

            socket.Send(new SocketData((int)SocketCommand.SEND_POINT, "", e.ClickedPoint));

            undoToolStripMenuItem.Enabled = false;

            Listen();
        }

        void ChessBoard_EndedGame(object sender, EventArgs e)
        {
            EndGame();
            socket.Send(new SocketData((int)SocketCommand.END_GAME, "", new Point()));
        }

        private void tmCoolDown_Tick(object sender, EventArgs e)
        {
            prcbCoolDown.PerformStep();

            if (prcbCoolDown.Value >= prcbCoolDown.Maximum)
            {
                EndGame();
                socket.Send(new SocketData((int)SocketCommand.TIME_OUT, "", new Point()));
            }
        }

        private void newGameToolStripMenuItem_Click(object sender, EventArgs e)
        {
            NewGame();
            socket.Send(new SocketData((int)SocketCommand.NEW_GAME, "", new Point()));
            pnlChessBoard.Enabled = true;
        }

        private void undoToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Undo();
        }

        private void quitToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Quit();
        }

        private void Main_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (MessageBox.Show("Bạn có chắc muốn thoát", "Thông báo", MessageBoxButtons.OKCancel) != System.Windows.Forms.DialogResult.OK)
            {
                e.Cancel = true;
            }
            else
            {
                try
                {
                    socket.Send(new SocketData((int)SocketCommand.QUIT, "", new Point()));
                }
                catch { }
            }
        }

        private void btnLAN_Click(object sender, EventArgs e)
        {
            socket.IP = txbIP.Text;

            if (!socket.ConnectServer())
            {
                socket.isServer = true;
                pnlChessBoard.Enabled = false; // Wait for handshake
                socket.CreateServer();
                
                Thread checkConnection = new Thread(() =>
                {
                    while (true)
                    {
                        try
                        {
                            if (socket.Send(new SocketData((int)SocketCommand.CHECK_CONNECTION, "", new Point())))
                            {
                                Listen();
                                break;
                            }
                        }
                        catch { }
                        Thread.Sleep(1000);
                    }
                });
                checkConnection.IsBackground = true;
                checkConnection.Start();
            }
            else
            {
                socket.isServer = false;
                pnlChessBoard.Enabled = false;
                Listen();
            }
        }

        private void Main_Shown(object sender, EventArgs e)
        {
            List<string> ips = socket.GetAllLocalIPv4();
            foreach (string ip in ips)
            {
                txbIP.Items.Add(ip);
            }
            
            if (txbIP.Items.Count > 0)
            {
                txbIP.SelectedIndex = 0;
            }
            else
            {
                txbIP.Text = "127.0.0.1";
            }
        }

        void Listen()
        {
            Thread listenThread = new Thread(() =>
            {
                try
                {
                    SocketData data = (SocketData)socket.Receive();

                    ProcessData(data);
                }
                catch (Exception e)
                {
                }
            });
            listenThread.IsBackground = true;
            listenThread.Start();
        }

        private void ProcessData(SocketData data)
        {
            switch (data.Command)
            {
                case (int)SocketCommand.CHECK_CONNECTION:
                    this.Invoke((MethodInvoker)(() =>
                    {
                        socket.Send(new SocketData((int)SocketCommand.SUCCESS_CONNECTION, "", new Point()));
                        MessageBox.Show("Kết nối thành công! Vui lòng đợi người chơi trước.");
                    }));
                    break;
                case (int)SocketCommand.SUCCESS_CONNECTION:
                    this.Invoke((MethodInvoker)(() =>
                    {
                        pnlChessBoard.Enabled = true;
                        MessageBox.Show("Kết nối thành công! Bạn có thể chơi ngay.");
                    }));
                    break;
                case (int)SocketCommand.NOTIFY:
                    MessageBox.Show(data.Message);
                    break;
                case (int)SocketCommand.NEW_GAME:
                    this.Invoke((MethodInvoker)(() =>
                    {
                        NewGame();
                        pnlChessBoard.Enabled = socket.isServer; // Only server starts enabled
                    }));
                    break;
                case (int)SocketCommand.SEND_POINT:
                    this.Invoke((MethodInvoker)(() =>
                    {
                        prcbCoolDown.Value = 0;
                        pnlChessBoard.Enabled = true;
                        tmCoolDown.Start();
                        ChessBoard.OtherPlayerMark(data.Point);
                        undoToolStripMenuItem.Enabled = true;
                    }));
                    break;
                case (int)SocketCommand.UNDO:
                    this.Invoke((MethodInvoker)(() =>
                    {
                        Undo();
                    }));
                    break;
                case (int)SocketCommand.END_GAME:
                    MessageBox.Show("Đã 5 con trên 1 hàng");
                    break;
                case (int)SocketCommand.TIME_OUT:
                    MessageBox.Show("Hết giờ");
                    break;
                case (int)SocketCommand.QUIT:
                    tmCoolDown.Stop();
                    MessageBox.Show("Người chơi đã thoát");
                    break;
                default:
                    break;
            }

            Listen();
        }

        #endregion

        private void pctbAvatar_Click(object sender, EventArgs e)
        {

        }
    }
}
