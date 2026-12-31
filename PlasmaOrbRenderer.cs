using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace program1_0
{
    public enum ModoPlasmaOrb
    {
        Iridescente,
        VerdeSucesso,
        VermelhoErro
    }

    /// <summary>
    /// Renderizador em 60 FPS do arco orbital neon de 3 filamentos concêntricos com brilho interno
    /// suave em meia-lua, zero texto no centro e alfa pré-multiplicado (Pbgra32) fundindo-se no fundo.
    /// </summary>
    public sealed class PlasmaOrbRenderer
    {
        public int Tamanho { get; }
        public WriteableBitmap Bitmap { get; }

        private readonly int[] _pixels;
        private readonly Int32Rect _dirtyRect;
        private readonly int _stride;

        private float _tempo;
        private float _pesoVerde;
        private float _pesoVermelho;
        private float _hoverAlvo;
        private float _hoverAtual;
        private ModoPlasmaOrb _modo = ModoPlasmaOrb.Iridescente;

        public PlasmaOrbRenderer(int tamanho = 260)
        {
            Tamanho = tamanho;
            _pixels = new int[tamanho * tamanho];
            _stride = tamanho * 4;
            _dirtyRect = new Int32Rect(0, 0, tamanho, tamanho);
            Bitmap = new WriteableBitmap(tamanho, tamanho, 96, 96, PixelFormats.Pbgra32, null);
            RenderizarFrame(0.016f);
        }

        public void DefinirModo(ModoPlasmaOrb modo)
        {
            _modo = modo;
        }

        public void DefinirHover(bool over)
        {
            _hoverAlvo = over ? 1f : 0f;
        }

        public void RenderizarFrame(float dtSegundos)
        {
            float dt = Math.Clamp(dtSegundos, 0.004f, 0.05f);
            _tempo += dt;
            _hoverAtual += (_hoverAlvo - _hoverAtual) * MathF.Min(1f, dt * 8f);

            float alvoVerde = _modo == ModoPlasmaOrb.VerdeSucesso ? 1f : 0f;
            float alvoVermelho = _modo == ModoPlasmaOrb.VermelhoErro ? 1f : 0f;
            float lerpCor = MathF.Min(1f, dt * 5f);
            _pesoVerde += (alvoVerde - _pesoVerde) * lerpCor;
            _pesoVermelho += (alvoVermelho - _pesoVermelho) * lerpCor;

            RenderizarParaBuffer(_pixels, Tamanho, _tempo, _pesoVerde, _pesoVermelho, _hoverAtual);
            Bitmap.WritePixels(_dirtyRect, _pixels, _stride, 0);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float TrailBehind(float pixAng, float headAng)
        {
            const float TwoPi = 6.2831853f;
            float d = (headAng - pixAng) % TwoPi;
            if (d < 0f) d += TwoPi;
            return d;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float StrandProfile(float r, float rTarget, float thickness, float trail, float arcLen, float tipFade)
        {
            const float TwoPi = 6.2831853f;
            float distFront = TwoPi - trail;
            float angMask;

            if (trail <= arcLen)
            {
                float u = trail / arcLen;
                float tailDecay = MathF.Pow(1f - u, 1.75f);
                float headSoft = SmoothStep(0f, tipFade, trail + tipFade * 0.6f);
                angMask = tailDecay * headSoft;
            }
            else if (distFront < tipFade)
            {
                angMask = SmoothStep(tipFade, 0f, distFront) * 0.60f;
            }
            else
            {
                return 0f;
            }

            float localThick = thickness * (0.50f + 0.50f * (1f - MathF.Min(1f, trail / arcLen)));
            float dr = (r - rTarget) / localThick;
            return MathF.Exp(-(dr * dr)) * angMask;
        }

        public static void RenderizarParaBuffer(
            int[] buffer,
            int tamanho,
            float t,
            float pesoVerde,
            float pesoVermelho,
            float hover)
        {
            const float TwoPi = 6.2831853f;
            float invHalf = 2.0f / tamanho;

            // Rotação horária contínua e fluida (~7.3s por volta, idêntica ao vídeo)
            float baseHead = -1.62f + t * (TwoPi / 7.3f);

            // Defasagem orgânica sutil entre as 3 pontas dos filamentos concêntricos
            float head1 = baseHead;
            float head2 = baseHead - (0.040f + 0.055f * (0.5f + 0.5f * MathF.Sin(t * 1.15f + 0.4f)));
            float head3 = baseHead - (0.085f + 0.085f * (0.5f + 0.5f * MathF.Cos(t * 0.88f + 1.2f)));

            float arc1 = 2.95f + 0.12f * MathF.Sin(t * 0.70f);
            float arc2 = 3.10f + 0.14f * MathF.Cos(t * 0.60f);
            float arc3 = 2.68f + 0.16f * MathF.Sin(t * 0.90f);

            const float rMain = 0.76f;
            const float rOuter = rMain + 0.017f;
            const float rMid = rMain;
            const float rInner = rMain - 0.017f;

            // Centros cartesianos das nuvens suaves internas em meia-lua (zero linha radial)
            float g1Ang = head1 - 0.28f;
            float g1x = MathF.Cos(g1Ang) * (rMain * 0.78f);
            float g1y = MathF.Sin(g1Ang) * (rMain * 0.78f);

            float g2Ang = head1 - 0.92f;
            float g2x = MathF.Cos(g2Ang) * (rMain * 0.68f);
            float g2y = MathF.Sin(g2Ang) * (rMain * 0.68f);

            float g3Ang = head1 - 1.65f;
            float g3x = MathF.Cos(g3Ang) * (rMain * 0.72f);
            float g3y = MathF.Sin(g3Ang) * (rMain * 0.72f);

            float tipX = MathF.Cos(head1) * rMain;
            float tipY = MathF.Sin(head1) * rMain;

            float pesoIdle = MathF.Max(0f, 1f - pesoVerde - pesoVermelho);
            float boost = 1.0f + hover * 0.18f;

            // Paletas: [Brilho Interno], [Filamento Neon], [Ponta Branca Incandescente]
            float mR = 0.54f * pesoIdle + 0.03f * pesoVerde + 0.64f * pesoVermelho;
            float mG = 0.03f * pesoIdle + 0.52f * pesoVerde + 0.04f * pesoVermelho;
            float mB = 0.68f * pesoIdle + 0.24f * pesoVerde + 0.09f * pesoVermelho;

            float aR = 0.88f * pesoIdle + 0.12f * pesoVerde + 1.00f * pesoVermelho;
            float aG = 0.14f * pesoIdle + 0.92f * pesoVerde + 0.16f * pesoVermelho;
            float aB = 1.00f * pesoIdle + 0.46f * pesoVerde + 0.22f * pesoVermelho;

            float hR = 1.00f * pesoIdle + 0.92f * pesoVerde + 1.00f * pesoVermelho;
            float hG = 0.92f * pesoIdle + 1.00f * pesoVerde + 0.92f * pesoVermelho;
            float hB = 1.00f * pesoIdle + 0.95f * pesoVerde + 0.94f * pesoVermelho;

            Parallel.For(0, tamanho, py =>
            {
                int row = py * tamanho;
                float ny = (py + 0.5f) * invHalf - 1.0f;

                for (int px = 0; px < tamanho; px++)
                {
                    float nx = (px + 0.5f) * invHalf - 1.0f;
                    float r2 = nx * nx + ny * ny;
                    if (r2 >= 1.0f)
                    {
                        buffer[row + px] = 0;
                        continue;
                    }

                    float r = MathF.Sqrt(r2);
                    float ang = MathF.Atan2(ny, nx);

                    float tr1 = TrailBehind(ang, head1);
                    float tr2 = TrailBehind(ang, head2);
                    float tr3 = TrailBehind(ang, head3);

                    // 3 filamentos finos concêntricos de laser
                    float s1 = StrandProfile(r, rOuter, 0.0080f, tr1, arc1, 0.018f);
                    float s2 = StrandProfile(r, rMid, 0.0072f, tr2, arc2, 0.018f);
                    float s3 = StrandProfile(r, rInner, 0.0066f, tr3, arc3, 0.018f);
                    float strands = MathF.Min(2.0f, s1 * 1.25f + s2 * 1.00f + s3 * 0.82f);

                    // Ponta branca incandescente nos primeiros ~42 graus de cada filamento
                    float tip1 = s1 * SmoothStep(0.85f, 0.0f, tr1);
                    float tip2 = s2 * SmoothStep(0.72f, 0.0f, tr2);
                    float tip3 = s3 * SmoothStep(0.58f, 0.0f, tr3);
                    float hotTip = MathF.Min(1.8f, tip1 * 1.25f + tip2 * 1.05f + tip3 * 0.85f);

                    // Halo apertado seguindo o arco
                    float haloArc = StrandProfile(r, rMain, 0.042f, tr1, arc1 + 0.18f, 0.24f) * 0.58f;

                    // Névoa luminosa interna aveludada em meia-lua (Gaussianas 2D contínuas)
                    float dx1 = nx - g1x, dy1 = ny - g1y;
                    float dx2 = nx - g2x, dy2 = ny - g2y;
                    float dx3 = nx - g3x, dy3 = ny - g3y;
                    float dtx = nx - tipX, dty = ny - tipY;

                    float d1 = dx1 * dx1 + dy1 * dy1;
                    float d2 = dx2 * dx2 + dy2 * dy2;
                    float d3 = dx3 * dx3 + dy3 * dy3;
                    float dTip = dtx * dtx + dty * dty;

                    float insideMask = SmoothStep(rMain + 0.055f, rMain - 0.035f, r);
                    float mistCloud = (MathF.Exp(-d1 / 0.18f) * 0.62f
                                     + MathF.Exp(-d2 / 0.24f) * 0.58f
                                     + MathF.Exp(-d3 / 0.17f) * 0.28f) * insideMask;

                    // Halo externo delicado junto à ponta
                    float outerBloom = (MathF.Exp(-dTip / 0.055f) * 0.34f + MathF.Exp(-d1 / 0.09f) * 0.16f) * SmoothStep(1.0f, 0.88f, r);
                    float outerZero = SmoothStep(1.0f, 0.91f, r);

                    float rLum = (mR * (mistCloud + outerBloom) + aR * (haloArc + strands * 0.92f) + hR * hotTip * 1.05f) * boost;
                    float gLum = (mG * (mistCloud + outerBloom) + aG * (haloArc + strands * 0.92f) + hG * hotTip * 1.05f) * boost;
                    float bLum = (mB * (mistCloud + outerBloom) + aB * (haloArc + strands * 0.92f) + hB * hotTip * 1.05f) * boost;

                    // Tone-mapping suave
                    float maxC = MathF.Max(rLum, MathF.Max(gLum, bLum));
                    if (maxC > 0.0001f)
                    {
                        float mapped = 1f - MathF.Exp(-maxC * 1.32f);
                        float sc = mapped / maxC;
                        rLum *= sc;
                        gLum *= sc;
                        bLum *= sc;
                    }

                    rLum *= outerZero;
                    gLum *= outerZero;
                    bLum *= outerZero;

                    // Pbgra32 (RGB pré-multiplicado com alpha = max(R, G, B) -> funde-se 100% no fundo #222630)
                    float alpha = Clamp01(MathF.Max(rLum, MathF.Max(gLum, bLum)));
                    byte a = (byte)(alpha * 255f);
                    byte rByte = (byte)MathF.Min(a, Clamp01(rLum) * 255f);
                    byte gByte = (byte)MathF.Min(a, Clamp01(gLum) * 255f);
                    byte bByte = (byte)MathF.Min(a, Clamp01(bLum) * 255f);

                    buffer[row + px] = (a << 24) | (rByte << 16) | (gByte << 8) | bByte;
                }
            });
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3.0f - 2.0f * t);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }
}
