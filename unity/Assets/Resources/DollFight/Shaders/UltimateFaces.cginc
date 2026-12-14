// Keep in sync with DuelUltimateStage.Batch.Face. The spare components store
// the shape offset and one flat-shaded normal shared by all four vertices.
struct UltimateFace
{
    float4 a, b, c, d, color;
};
StructuredBuffer<UltimateFace> _UltimateFaces;
int _UltimateFaceStart;

float3 UltimateCorner(UltimateFace f, uint corner)
{
    return corner == 0 ? f.a.xyz : corner == 1 ? f.b.xyz : corner == 2 ? f.c.xyz : f.d.xyz;
}
