import { networkInterfaces } from 'node:os';

export interface LanAddress {
  name: string;
  address: string;
  score: number;
}

const WIFI = /wi-?fi|wlan|wireless|无线/i;
// Windows「移动热点」的虚拟网卡名为「本地连接* N」/「Local Area Connection* N」，网段固定 192.168.137.x
const HOTSPOT = /local area connection\*|本地连接\*/i;
const VIRTUAL =
  /vmware|virtualbox|vbox|vethernet|hyper-v|wsl|docker|tailscale|zerotier|hamachi|radmin|clash|mihomo|\bmeta\b|\btun\b|\btap\b|bluetooth|蓝牙/i;

function isPrivate(ip: string): boolean {
  const [a, b] = ip.split('.').map(Number);
  return a === 10 || (a === 172 && b >= 16 && b <= 31) || (a === 192 && b === 168);
}

/** 本机可用的局域网 IPv4，最可能是手机能连上的排在最前（优先 Wi‑Fi 或热点网卡） */
export function lanAddresses(): LanAddress[] {
  const found: LanAddress[] = [];
  for (const [name, infos] of Object.entries(networkInterfaces())) {
    for (const info of infos ?? []) {
      if (info.family !== 'IPv4' || info.internal) continue;
      const ip = info.address;
      // 169.254.x.x：没拿到 DHCP 的自动地址；198.18.0.0/15：代理软件 TUN 网卡常用的测试网段
      if (ip.startsWith('169.254.') || /^198\.1[89]\./.test(ip)) continue;
      let score = 0;
      if (isPrivate(ip)) score += 2;
      if (WIFI.test(name)) score += 4;
      if (HOTSPOT.test(name) || ip.startsWith('192.168.137.')) score += 4;
      if (VIRTUAL.test(name)) score -= 6;
      found.push({ name, address: ip, score });
    }
  }
  return found.sort((a, b) => b.score - a.score);
}
