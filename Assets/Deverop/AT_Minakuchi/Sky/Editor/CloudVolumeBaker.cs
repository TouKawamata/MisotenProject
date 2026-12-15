using System;
using System.IO;
using UnityEditor;

namespace Minakuchi.Sky.Editor
{
    public static class CloudVolumeBaker
    {
        private const string Root = "Assets/Deverop/AT_Minakuchi/Sky/";
        private const int Width = 128, Height = 32;

        [MenuItem("Tools/Minakuchi/立体雲の形と影を再ベイク")]
        public static void Bake()
        {
            var bytes = Generate(File.ReadAllBytes(Root + "CloudShape.bytes"));
            string path = Root + "BakedCloudVolume.bytes";
            File.WriteAllBytes(path, bytes);
            AssetDatabase.ImportAsset(path);
        }

        private static int Index(int x, int y, int z) =>
            ((z & 127) * Height + y) * Width + (x & 127);

        private static byte Pack(float value) =>
            (byte)Math.Min(255, Math.Max(0, (int)(value * 255 + 0.5f)));

        // Integrate density along the sun path at a reference coverage of 0.6.
        // One thickness spans 400 / (1200 * 4) of the repeating horizontal tile.
        private static byte Shadow(float[] field, int x, int y, int z, int direction)
        {
            float sum = 0;
            const int samples = 12;
            for (int k = 0; k < samples; k++)
            {
                float t = (k + 0.5f) * 0.9f / samples;
                int sy = y + (int)Math.Round(t * Height * (direction == 0 ? 1 : 0.17));
                if (sy >= Height) break;
                float distance = direction * t * Width / 12f;
                int sx = x + (int)Math.Round(distance * 0.4162);
                int sz = z + (int)Math.Round(distance * 0.8925);
                float a = Math.Max(0f, Math.Min(1f, (field[Index(sx, sy, sz)] - 0.514f) / 0.15f));
                sum += a * a * (3 - 2 * a);
            }
            return Pack(sum / samples);
        }

        public static byte[] Generate(byte[] noise)
        {
            if (noise.Length != 64 * 64 * 64 * 4) throw new InvalidDataException("CloudShape.bytes");
            var field = new float[Width * Height * Width];
            var bytes = new byte[field.Length * 4];
            for (int z = 0; z < Width; z++)
            for (int x = 0; x < Width; x++)
            {
                float baseShape = DistantCloudImage.Shape((x + 0.5f) * 8 / Width, (z + 0.5f) * 8 / Width);
                for (int y = 0; y < Height; y++)
                {
                    float h = (y + 0.5f) / Height;
                    float turbulence = noise[4 * (((z & 63) * 64 + y) * 64 + (x & 63)) + 1] / 255f;
                    float edge = (float)Math.Pow(Math.Abs(2 * h - 1), 1.6);
                    field[Index(x, y, z)] = baseShape + (turbulence - 0.5f) * 0.32f - edge * 0.65f;
                }
            }
            // RGBA = continuous shape, morning occlusion, noon occlusion, evening occlusion.
            for (int z = 0; z < Width; z++)
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                int i = Index(x, y, z);
                bytes[i * 4] = Pack(field[i]);
                bytes[i * 4 + 1] = Shadow(field, x, y, z, 1);
                bytes[i * 4 + 2] = Shadow(field, x, y, z, 0);
                bytes[i * 4 + 3] = Shadow(field, x, y, z, -1);
            }
            return bytes;
        }
    }
}
