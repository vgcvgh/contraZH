// Draws an object's collision footprint on the ground as a glowing hexagon. Two flat sides run along the
// footprint's length and two points close its ends, so a round footprint gives a regular hexagon.
//
// RING draws a circle in the same style instead, for a range.
//
// TEXCOORD0 spans the decal from 0 to 1 along the object's axes. COLOR0 carries the tint and opacity.

float4 Extent : register(c0);   // xy = decal size, z = 1 when the points lie along y, w = half width between the flat sides
float4 Shape  : register(c1);   // xy = outward normal of the slanted sides, z = distance to the points or the ring's radius, w = line half width
float4 Motion : register(c2);   // xy = sweep direction, z = 1 / inner glow reach, w = 1 / outer glow reach
float4 Glow   : register(c3);   // x = glow strength, y = half length of each of the two cuts

struct PsIn
{
    float4 Tint : COLOR0;
    float2 UV   : TEXCOORD0;
};

float4 main(PsIn input) : COLOR
{
    float2 position = (input.UV - 0.5f) * Extent.xy;

    // The signed distance to the outline, negative inside it, and the distance along it from the nearest cut.
#if defined(RING)
    float edge = length(position) - Shape.z;
    float fromCut = abs(position.x);
#else
    // One quadrant stands for all four. Only the flat sides are cut.
    float2 quadrant = abs(lerp(position.xy, position.yx, Extent.z));
    float flatSide = quadrant.y - Extent.w;
    float slantSide = dot(quadrant - float2(Shape.z, 0.0f), Shape.xy);
    float edge = max(flatSide, slantSide);
    float fromCut = (flatSide > slantSide) ? quadrant.x : Shape.z;
    if (Glow.z > 2.5f)
    {
        float2 extent = float2(Shape.z, Extent.w);
        float2 corner = abs(position) - extent + Glow.w;
        edge = length(max(corner, 0.0f)) + min(max(corner.x, corner.y), 0.0f) - Glow.w;
    }
    else if (Glow.z > 1.5f)
    {
        // The forward point follows local X; the rear closes with a flat edge.
        slantSide = dot(float2(position.x - Shape.z, abs(position.y)), Shape.xy);
        float rearSide = -position.x - Glow.w;
        edge = max(flatSide, max(slantSide, rearSide));
        fromCut = (flatSide > max(slantSide, rearSide)) ? abs(position.x) : Shape.z;
    }
#endif

    // The line keeps a pixel and a half of width when the camera pulls back.
    float pixel = max(fwidth(edge), 0.0001f);
    float halfWidth = max(Shape.w, pixel * 0.75f);
    float outline = saturate((halfWidth - abs(edge)) / pixel + 0.5f);

#if defined(RING)
    if (Glow.z > 0.5f)
    {
        float thinWidth = max(Shape.w, pixel * 0.5f);
        outline = saturate((thinWidth - abs(edge)) / pixel + 0.5f);
        // The chevron follows the object's forward axis without widening the ring.
        float arrowSize = clamp(Shape.z * 0.28f, 2.5f, 5.0f);
        float2 arrow = position - float2(Shape.z + 2.0f, 0.0f);
        float arrowEdge = abs(arrow.x + abs(arrow.y)) * 0.70710678f;
        float arrowPixel = max(fwidth(arrowEdge), 0.0001f);
        float mark = saturate((max(Shape.w, arrowPixel * 0.65f) - arrowEdge) / arrowPixel + 0.5f);
        mark *= saturate((arrowSize - abs(arrow.y)) / arrowPixel + 0.5f);
        mark *= saturate((arrow.x + arrowSize) / arrowPixel + 0.5f) * saturate(-arrow.x / arrowPixel + 0.5f);
        float gap = saturate((abs(position.y) - arrowSize * 0.7f) / pixel + 0.5f);
        outline *= lerp(1.0f, max(gap, step(position.x, 0.0f)), Glow.w);
        return float4(input.Tint.rgb, max(outline, mark * Glow.w) * input.Tint.a);
    }
#endif

    // Two cuts open the outline around the middle of its sides, which leaves it as two brackets.
    float linked = (Glow.z > 2.5f) ? 1.0f : saturate((fromCut - Glow.y) / pixel + 0.5f);
    outline *= linked;

    // The glow near the outline opens with it, and deeper inside it stays whole.
    float glow = (edge < 0.0f) ? exp(edge * Motion.z) : exp(-edge * Motion.w);
    glow *= max(linked, saturate(-edge * Motion.z));

    // Two highlights travel around the outline, opposite each other.
    float along = dot(normalize(position + 0.0001f), Motion.xy);
    float hot = pow(abs(along), 12.0f);

    float alpha = saturate(outline * (0.65f + 0.35f * hot) + glow * Glow.x * (1.0f + hot));
    float3 color = lerp(input.Tint.rgb, 1.0f, outline * hot * 0.6f);
    return float4(color, alpha * input.Tint.a);
}
