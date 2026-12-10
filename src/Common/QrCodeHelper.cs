using System.Globalization;
using System.Text;

namespace AxoClient.Common
{
    public sealed class QrCodeHelper : IQrCodeHelper
    {
        private readonly int[] _totalCodewords = [0, 26, 44, 70, 100, 134, 172, 196, 242, 292, 346];
        private readonly int[] _eccPerBlock = [0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26];
        private readonly int[] _blocks = [0, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5];
        private readonly int[][] _alignment =
        [
            [], [], [6, 18], [6, 22], [6, 26], [6, 30], [6, 34], [6, 22, 38], [6, 24, 42], [6, 26, 46], [6, 28, 50]
        ];

        public async Task<bool[,]> Encode(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            var version = 1;
            for (; version <= 10; version++)
            {
                if (await dataCapacity(version) * 8 >= 4 + await countBits(version) + bytes.Length * 8)
                {
                    break;
                }
            }
            if (version > 10)
            {
                throw new ArgumentException("Text zu lang für einen QR-Code bis Version 10", nameof(text));
            }

            var code = new Matrix(version);
            await drawFunctionPatterns(code);
            await code.Place(await addEccAndInterleave(version, await dataCodewords(version, bytes)));

            var bestMask = 0;
            var bestPenalty = int.MaxValue;
            for (var mask = 0; mask < 8; mask++)
            {
                await code.ApplyMask(mask);
                await drawFormatBits(code, mask);
                var penalty = await code.Penalty();
                if (penalty < bestPenalty)
                {
                    bestPenalty = penalty;
                    bestMask = mask;
                }
                await code.ApplyMask(mask);
            }
            await code.ApplyMask(bestMask);
            await drawFormatBits(code, bestMask);
            return code.Modules;
        }

        public async Task<string> Svg(string text)
        {
            var modules = await Encode(text);
            var size = modules.GetLength(0);
            const int quiet = 4;
            var path = new StringBuilder();
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    if (modules[y, x])
                    {
                        path.Append(CultureInfo.InvariantCulture, $"M{x + quiet},{y + quiet}h1v1h-1z");
                    }
                }
            }
            var total = size + quiet * 2;
            return $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {total} {total}\" shape-rendering=\"crispEdges\">" +
                   $"<rect width=\"{total}\" height=\"{total}\" fill=\"#fff\"/><path d=\"{path}\" fill=\"#000\"/></svg>";
        }

        private Task<int> countBits(int version) => Task.FromResult(version <= 9 ? 8 : 16);

        private Task<int> dataCapacity(int version) => Task.FromResult(_totalCodewords[version] - _eccPerBlock[version] * _blocks[version]);

        private async Task<byte[]> dataCodewords(int version, byte[] bytes)
        {
            var bits = new List<bool>();
            Task append(int value, int length)
            {
                for (var i = length - 1; i >= 0; i--)
                {
                    bits.Add(((value >> i) & 1) != 0);
                }

                return Task.CompletedTask;
            }

            await append(0b0100, 4);
            await append(bytes.Length, await countBits(version));
            foreach (var value in bytes)
            {
                await append(value, 8);
            }

            var capacityBits = await dataCapacity(version) * 8;
            await append(0, Math.Min(4, capacityBits - bits.Count));
            await append(0, (8 - bits.Count % 8) % 8);
            for (var pad = 0xEC; bits.Count < capacityBits; pad ^= 0xEC ^ 0x11)
            {
                await append(pad, 8);
            }

            var result = new byte[bits.Count / 8];
            for (var i = 0; i < bits.Count; i++)
            {
                if (bits[i])
                {
                    result[i >> 3] |= (byte)(0x80 >> (i & 7));
                }
            }
            return result;
        }

        private async Task<byte[]> addEccAndInterleave(int version, byte[] data)
        {
            var blockCount = _blocks[version];
            var eccLength = _eccPerBlock[version];
            var raw = _totalCodewords[version];
            var shortBlocks = blockCount - raw % blockCount;
            var shortLength = raw / blockCount;
            var divisor = await reedSolomonDivisor(eccLength);
            var blocks = new List<byte[]>();
            for (int i = 0, offset = 0; i < blockCount; i++)
            {
                var length = shortLength - eccLength + (i < shortBlocks ? 0 : 1);
                var block = data[offset..(offset + length)];
                offset += length;
                var ecc = await reedSolomonRemainder(block, divisor);
                blocks.Add([.. block, .. i < shortBlocks ? new byte[] { 0 } : [], .. ecc]);
            }

            var result = new List<byte>(raw);
            for (var i = 0; i < blocks[0].Length; i++)
            {
                for (var j = 0; j < blocks.Count; j++)
                {
                    if (i != shortLength - eccLength || j >= shortBlocks)
                    {
                        result.Add(blocks[j][i]);
                    }
                }
            }
            return [.. result];
        }

        private async Task<byte[]> reedSolomonDivisor(int degree)
        {
            var result = new byte[degree];
            result[degree - 1] = 1;
            byte root = 1;
            for (var i = 0; i < degree; i++)
            {
                for (var j = 0; j < degree; j++)
                {
                    result[j] = await multiply(result[j], root);
                    if (j + 1 < degree)
                    {
                        result[j] ^= result[j + 1];
                    }
                }
                root = await multiply(root, 0x02);
            }
            return result;
        }

        private async Task<byte[]> reedSolomonRemainder(byte[] data, byte[] divisor)
        {
            var result = new byte[divisor.Length];
            foreach (var value in data)
            {
                var factor = (byte)(value ^ result[0]);
                Array.Copy(result, 1, result, 0, result.Length - 1);
                result[^1] = 0;
                for (var i = 0; i < divisor.Length; i++)
                {
                    result[i] ^= await multiply(divisor[i], factor);
                }
            }
            return result;
        }

        internal Task<byte> multiply(byte x, byte y)
        {
            var z = 0;
            for (var i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return Task.FromResult((byte)z);
        }

        private async Task drawFunctionPatterns(Matrix code)
        {
            var size = code.Size;
            for (var i = 0; i < size; i++)
            {
                await code.SetFunction(6, i, i % 2 == 0);
                await code.SetFunction(i, 6, i % 2 == 0);
            }

            await drawFinder(code, 3, 3);
            await drawFinder(code, size - 4, 3);
            await drawFinder(code, 3, size - 4);

            var positions = _alignment[code.Version];
            var last = positions.Length - 1;
            for (var i = 0; i < positions.Length; i++)
            {
                for (var j = 0; j < positions.Length; j++)
                {
                    if ((i == 0 && j == 0) || (i == 0 && j == last) || (i == last && j == 0))
                    {
                        continue;
                    }

                    for (var dy = -2; dy <= 2; dy++)
                    {
                        for (var dx = -2; dx <= 2; dx++)
                        {
                            await code.SetFunction(positions[i] + dx, positions[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
                        }
                    }
                }
            }

            await drawFormatBits(code, 0);
            if (code.Version >= 7)
            {
                var remainder = code.Version;
                for (var i = 0; i < 12; i++)
                {
                    remainder = (remainder << 1) ^ ((remainder >> 11) * 0x1F25);
                }
                var bits = (code.Version << 12) | remainder;
                for (var i = 0; i < 18; i++)
                {
                    var dark = ((bits >> i) & 1) != 0;
                    var a = size - 11 + i % 3;
                    var b = i / 3;
                    await code.SetFunction(a, b, dark);
                    await code.SetFunction(b, a, dark);
                }
            }
        }

        private async Task drawFinder(Matrix code, int centerX, int centerY)
        {
            for (var dy = -4; dy <= 4; dy++)
            {
                for (var dx = -4; dx <= 4; dx++)
                {
                    int x = centerX + dx, y = centerY + dy;
                    if (x >= 0 && x < code.Size && y >= 0 && y < code.Size)
                    {
                        var distance = Math.Max(Math.Abs(dx), Math.Abs(dy));
                        await code.SetFunction(x, y, distance != 2 && distance != 4);
                    }
                }
            }
        }

        private async Task drawFormatBits(Matrix code, int mask)
        {
            var data = (0b00 << 3) | mask;
            var remainder = data;
            for (var i = 0; i < 10; i++)
            {
                remainder = (remainder << 1) ^ ((remainder >> 9) * 0x537);
            }
            var bits = ((data << 10) | remainder) ^ 0x5412;
            Task<bool> bit(int index) => Task.FromResult(((bits >> index) & 1) != 0);

            var size = code.Size;
            for (var i = 0; i <= 5; i++)
            {
                await code.SetFunction(8, i, await bit(i));
            }
            await code.SetFunction(8, 7, await bit(6));
            await code.SetFunction(8, 8, await bit(7));
            await code.SetFunction(7, 8, await bit(8));
            for (var i = 9; i < 15; i++)
            {
                await code.SetFunction(14 - i, 8, await bit(i));
            }
            for (var i = 0; i < 8; i++)
            {
                await code.SetFunction(size - 1 - i, 8, await bit(i));
            }
            for (var i = 8; i < 15; i++)
            {
                await code.SetFunction(8, size - 15 + i, await bit(i));
            }
            await code.SetFunction(8, size - 8, true);
        }

        private sealed class Matrix
        {
            private readonly bool[,] _function;

            public Matrix(int version)
            {
                Version = version;
                Size = version * 4 + 17;
                Modules = new bool[Size, Size];
                _function = new bool[Size, Size];
            }

            public int Version { get; }
            public int Size { get; }
            public bool[,] Modules { get; }

            public Task SetFunction(int x, int y, bool dark)
            {
                Modules[y, x] = dark;
                _function[y, x] = true;
                return Task.CompletedTask;
            }

            public Task Place(byte[] data)
            {
                var index = 0;
                for (var right = Size - 1; right >= 1; right -= 2)
                {
                    if (right == 6)
                    {
                        right = 5;
                    }

                    for (var vertical = 0; vertical < Size; vertical++)
                    {
                        for (var j = 0; j < 2; j++)
                        {
                            var x = right - j;
                            var upward = ((right + 1) & 2) == 0;
                            var y = upward ? Size - 1 - vertical : vertical;
                            if (!_function[y, x] && index < data.Length * 8)
                            {
                                Modules[y, x] = ((data[index >> 3] >> (7 - (index & 7))) & 1) != 0;
                                index++;
                            }
                        }
                    }
                }

                return Task.CompletedTask;
            }

            public Task ApplyMask(int mask)
            {
                for (var y = 0; y < Size; y++)
                {
                    for (var x = 0; x < Size; x++)
                    {
                        var invert = mask switch
                        {
                            0 => (x + y) % 2 == 0,
                            1 => y % 2 == 0,
                            2 => x % 3 == 0,
                            3 => (x + y) % 3 == 0,
                            4 => (x / 3 + y / 2) % 2 == 0,
                            5 => x * y % 2 + x * y % 3 == 0,
                            6 => (x * y % 2 + x * y % 3) % 2 == 0,
                            _ => ((x + y) % 2 + x * y % 3) % 2 == 0
                        };
                        if (invert && !_function[y, x])
                        {
                            Modules[y, x] = !Modules[y, x];
                        }
                    }
                }

                return Task.CompletedTask;
            }

            public async Task<int> Penalty()
            {
                var penalty = 0;
                for (var line = 0; line < Size; line++)
                {
                    penalty += await runPenalty(index => Modules[line, index]) + await runPenalty(index => Modules[index, line]);
                    penalty += await finderPenalty(index => Modules[line, index]) + await finderPenalty(index => Modules[index, line]);
                }
                var dark = 0;
                for (var y = 0; y < Size; y++)
                {
                    for (var x = 0; x < Size; x++)
                    {
                        if (Modules[y, x])
                        {
                            dark++;
                        }
                        if (x < Size - 1 && y < Size - 1 && Modules[y, x] == Modules[y, x + 1] && Modules[y, x] == Modules[y + 1, x]
                            && Modules[y, x] == Modules[y + 1, x + 1])
                        {
                            penalty += 3;
                        }
                    }
                }
                var total = Size * Size;
                penalty += (Math.Abs(dark * 20 - total * 10) + total - 1) / total * 10;
                return penalty;
            }

            private Task<int> runPenalty(Func<int, bool> at)
            {
                var penalty = 0;
                var run = 1;
                for (var i = 1; i <= Size; i++)
                {
                    if (i < Size && at(i) == at(i - 1))
                    {
                        run++;
                        continue;
                    }
                    if (run >= 5)
                    {
                        penalty += run - 2;
                    }
                    run = 1;
                }
                return Task.FromResult(penalty);
            }

            private async Task<int> finderPenalty(Func<int, bool> at)
            {
                bool[] pattern = [true, false, true, true, true, false, true];
                var penalty = 0;
                for (var start = 0; start + 7 <= Size; start++)
                {
                    var matches = true;
                    for (var k = 0; k < 7 && matches; k++)
                    {
                        matches = at(start + k) == pattern[k];
                    }
                    if (!matches)
                    {
                        continue;
                    }

                    Task<bool> light(int from, int count)
                    {
                        for (var k = from; k < from + count; k++)
                        {
                            if (k >= 0 && k < Size && at(k))
                            {
                                return Task.FromResult(false);
                            }
                        }
                        return Task.FromResult(true);
                    }

                    if (await light(start - 4, 4) || await light(start + 7, 4))
                    {
                        penalty += 40;
                    }
                }
                return penalty;
            }
        }
    }
}
