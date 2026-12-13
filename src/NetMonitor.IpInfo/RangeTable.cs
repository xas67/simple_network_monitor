using System.Net;
using System.Net.Sockets;
using NetMonitor.Core.Net;

namespace NetMonitor.IpInfo;

/// <summary>
/// Sıralı IP aralıkları üzerinde ikili arama yapan tablo. Yüz binlerce aralıkla hızlı çalışır.
/// Çakışan aralıklarda en dar olan (en özel) aralık kazanır.
/// </summary>
public sealed class RangeTable<T>
{
    private readonly Part _v4;
    private readonly Part _v6;

    public RangeTable(IEnumerable<(IpRange Range, T Value)> items)
    {
        var list = items.ToList();
        _v4 = new Part(list.Where(i => i.Range.Family == AddressFamily.InterNetwork));
        _v6 = new Part(list.Where(i => i.Range.Family == AddressFamily.InterNetworkV6));
    }

    public int Count => _v4.Count + _v6.Count;

    public bool TryFind(IPAddress address, out T value, out IpRange range)
    {
        address = IpRange.Normalize(address);
        var part = address.AddressFamily == AddressFamily.InterNetwork ? _v4 : _v6;
        return part.TryFind(IpRange.ToNumber(address), out value, out range);
    }

    private sealed class Part
    {
        private readonly UInt128[] _starts;
        private readonly (IpRange Range, T Value)[] _items;
        // Çakışmaları doğru çözmek için: i. öğeye kadar olan en büyük bitiş değeri.
        private readonly UInt128[] _maxEnd;

        public Part(IEnumerable<(IpRange Range, T Value)> items)
        {
            _items = items.OrderBy(i => i.Range.Start).ThenByDescending(i => i.Range.End).ToArray();
            _starts = _items.Select(i => i.Range.Start).ToArray();
            _maxEnd = new UInt128[_items.Length];
            UInt128 max = 0;
            for (int i = 0; i < _items.Length; i++)
            {
                if (_items[i].Range.End > max) max = _items[i].Range.End;
                _maxEnd[i] = max;
            }
        }

        public int Count => _items.Length;

        public bool TryFind(UInt128 ip, out T value, out IpRange range)
        {
            value = default!;
            range = default;
            // ip'den küçük/eşit başlangıca sahip son öğe
            int lo = 0, hi = _starts.Length - 1, idx = -1;
            while (lo <= hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (_starts[mid] <= ip) { idx = mid; lo = mid + 1; }
                else hi = mid - 1;
            }
            bool found = false;
            UInt128 bestSize = UInt128.MaxValue;
            for (int i = idx; i >= 0 && _maxEnd[i] >= ip; i--)
            {
                var r = _items[i].Range;
                if (r.End < ip) continue;
                var size = r.End - r.Start;
                if (!found || size < bestSize)
                {
                    found = true;
                    bestSize = size;
                    value = _items[i].Value;
                    range = r;
                }
            }
            return found;
        }
    }
}
