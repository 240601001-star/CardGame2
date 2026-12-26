using System;

namespace CardGame.Online
{
    /// <summary>
    /// Small camera pictures for the other player. They travel in pieces that may get lost; an incomplete
    /// picture is simply skipped, so a bad connection never delays the match itself.
    /// </summary>
    public static class TrioPicture
    {
        public const int MaxBytes = 32000, PieceBytes = 1000, HeaderBytes = 5, MaxSide = 640;
        private const byte Mark = 0x56;

        public static int PieceCount(int length) => (length + PieceBytes - 1) / PieceBytes;
        public static byte[] Piece(byte[] picture, ushort number, int index)
        {
            int start = index * PieceBytes, size = Math.Min(PieceBytes, picture.Length - start); var piece = new byte[HeaderBytes + size];
            piece[0] = Mark; piece[1] = (byte)number; piece[2] = (byte)(number >> 8); piece[3] = (byte)index; piece[4] = (byte)PieceCount(picture.Length);
            Array.Copy(picture, start, piece, HeaderBytes, size); return piece;
        }

        /// <summary>
        /// The bytes come from another device: only a plain JPEG of a small, stated size is handed to the decoder.
        /// </summary>
        public static bool IsAcceptable(byte[] data)
        {
            if (data == null || data.Length < 100 || data.Length > MaxBytes || data[0] != 0xFF || data[1] != 0xD8 || data[2] != 0xFF) return false;
            int at = 2;
            while (at + 9 < data.Length)
            {
                if (data[at] != 0xFF) return false;
                byte kind = data[at + 1]; int size = data[at + 2] << 8 | data[at + 3]; if (size < 2) return false;
                if (kind == 0xC0 || kind == 0xC2)
                {
                    int height = data[at + 5] << 8 | data[at + 6], width = data[at + 7] << 8 | data[at + 8];
                    return width >= 16 && height >= 16 && width <= MaxSide && height <= MaxSide;
                }
                if (kind == 0xDA || kind == 0xD9 || kind == 0xD8) return false;
                at += 2 + size;
            }
            return false;
        }

        /// <summary>Puts the pieces of the newest picture together.</summary>
        public sealed class Collector
        {
            private readonly byte[] buffer = new byte[MaxBytes + PieceBytes];
            private readonly bool[] have = new bool[MaxBytes / PieceBytes + 1];
            private int number = -1, count, got, lastSize;
            public bool Add(byte[] piece, out byte[] picture)
            {
                picture = null;
                if (piece == null || piece.Length <= HeaderBytes || piece.Length > HeaderBytes + PieceBytes || piece[0] != Mark) return false;
                int n = piece[1] | piece[2] << 8, index = piece[3], total = piece[4], size = piece.Length - HeaderBytes;
                if (total < 1 || total > MaxBytes / PieceBytes || index >= total || (index < total - 1 && size != PieceBytes)) return false;
                if (n != number)
                {
                    if (number >= 0 && (short)(n - number) < 0) return false; // late piece of an older picture
                    number = n; count = total; got = lastSize = 0; Array.Clear(have, 0, have.Length);
                }
                if (total != count || have[index]) return false;
                have[index] = true; got++; if (index == total - 1) lastSize = size; Array.Copy(piece, HeaderBytes, buffer, index * PieceBytes, size);
                if (got < count) return false;
                picture = new byte[(count - 1) * PieceBytes + lastSize]; Array.Copy(buffer, picture, picture.Length); return true;
            }
        }
    }
}
