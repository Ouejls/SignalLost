// 选择二维码里用的局域网 IPv4：优先 Wi‑Fi 或热点网卡，排除虚拟网卡和代理软件的 TUN 网卡。
// 规则和 protocol/mock-pc/src/lan.ts 一致。

using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace SignalLost.Prototypes.PhoneTerminal
{
    public static class LanAddress
    {
        public readonly struct Candidate
        {
            public readonly string Name;
            public readonly string Address;
            public readonly int Score;

            public Candidate(string name, string address, int score)
            {
                Name = name;
                Address = address;
                Score = score;
            }
        }

        private static readonly Regex Wifi = new(@"wi-?fi|wlan|wireless|无线", RegexOptions.IgnoreCase);
        // Windows「移动热点」的虚拟网卡名为「本地连接* N」/「Local Area Connection* N」，网段固定 192.168.137.x
        private static readonly Regex Hotspot = new(@"local area connection\*|本地连接\*", RegexOptions.IgnoreCase);
        private static readonly Regex Virtual = new(
            @"vmware|virtualbox|vbox|vethernet|hyper-v|wsl|docker|tailscale|zerotier|hamachi|radmin|clash|mihomo|\bmeta\b|\btun\b|\btap\b|bluetooth|蓝牙",
            RegexOptions.IgnoreCase);

        /// <summary>本机可用的局域网 IPv4，最可能是手机能连上的排在最前</summary>
        public static List<Candidate> Find()
        {
            var found = new List<Candidate>();
            NetworkInterface[] interfaces;
            try
            {
                interfaces = NetworkInterface.GetAllNetworkInterfaces();
            }
            catch (NetworkInformationException)
            {
                return found;
            }
            foreach (var nic in interfaces)
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var label = $"{nic.Name} {nic.Description}";
                foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var ip = unicast.Address.ToString();
                    // 169.254.x.x：没拿到 DHCP 的自动地址；198.18.0.0/15：代理软件 TUN 网卡常用的测试网段
                    if (ip.StartsWith("169.254.") || ip.StartsWith("198.18.") || ip.StartsWith("198.19.")) continue;
                    var score = 0;
                    if (IsPrivate(ip)) score += 2;
                    if (Wifi.IsMatch(label) || nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) score += 4;
                    if (Hotspot.IsMatch(label) || ip.StartsWith("192.168.137.")) score += 4;
                    if (Virtual.IsMatch(label)) score -= 6;
                    found.Add(new Candidate(nic.Name, ip, score));
                }
            }
            return found.OrderByDescending(c => c.Score).ToList();
        }

        private static bool IsPrivate(string ip)
        {
            var parts = ip.Split('.').Select(int.Parse).ToArray();
            return parts[0] == 10 || (parts[0] == 172 && parts[1] >= 16 && parts[1] <= 31) || (parts[0] == 192 && parts[1] == 168);
        }
    }
}
