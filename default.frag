#version 300 es
precision highp float;
precision highp sampler2DShadow;

in vec4 oViewPos;
in vec2 oUv;
in vec4 oColor;
in vec4 oLightResult;

// --- SHADOW MAPPING ---
uniform bool              uShadowEnabled;
uniform float             uShadowStrength;
uniform int               uShadowCascadeCount;
uniform bool              uShadowSmooth;
uniform float             uShadowFilterRadius;

uniform sampler2DShadow   uShadowMap0;
uniform sampler2DShadow   uShadowMap1;
uniform sampler2DShadow   uShadowMap2;
uniform sampler2DShadow   uShadowMap3;

uniform float             uShadowSplit0;
uniform float             uShadowSplit1;
uniform float             uShadowSplit2;
uniform float             uShadowSplit3;

uniform float             uShadowBias0;
uniform float             uShadowBias1;
uniform float             uShadowBias2;
uniform float             uShadowBias3;

uniform float             uShadowNormalBias0;
uniform float             uShadowNormalBias1;
uniform float             uShadowNormalBias2;
uniform float             uShadowNormalBias3;

uniform vec2              uAlphaTest;
uniform bool              uAlphaToCoverage;
uniform sampler2D         uTexture;

struct Light
{
	vec3 position;
	vec3 ambient;
	vec3 diffuse;
	vec3 specular;
	vec4 lightModel;
};
uniform Light uLight;

in vec3  vNormal;
in vec4  vPosLightSpace0;
in vec4  vPosLightSpace1;
in vec4  vPosLightSpace2;
in vec4  vPosLightSpace3;
uniform int uMaterialFlags;
uniform float uBrightness;
uniform float uOpacity;
uniform bool uIsFog;
uniform float uFogStart;
uniform float uFogEnd;
uniform vec3  uFogColor;
uniform float uFogDensity;
uniform bool uFogIsLinear;
out vec4 fragColor;

const float SHADOW_TWO_PI = 6.28318530718;
const float SHADOW_MIN_RADIUS = 0.5;
const float SHADOW_MAX_RADIUS = 3.0;
const float SHADOW_MIN_BLEND = 8.0;
const float SHADOW_MAX_BLEND = 40.0;
const float SHADOW_BLEND_FRACTION = 0.2;
const float SHADOW_BIAS_GUARD_TEXELS = 4.0;
const float SHADOW_BIAS_EPSILON = 0.00002;

float interleavedGradientNoise(vec2 p) {
    const vec3 magic = vec3(0.06711056, 0.00583715, 52.9829189);
    return fract(magic.z * fract(dot(p, magic.xy)));
}

const vec2 VOGEL_DISK_5[5] = vec2[5](
    vec2(0.31622777, 0.0),
    vec2(-0.40387357, 0.36998127),
    vec2(0.06181932, -0.70439930),
    vec2(0.50905647, 0.66397403),
    vec2(-0.93418124, -0.16524351)
);

vec2 vogelDiskSample(int i, float cosPhi, float sinPhi) {
    vec2 o = VOGEL_DISK_5[i];
    return vec2(o.x * cosPhi - o.y * sinPhi, o.x * sinPhi + o.y * cosPhi);
}

// ACES Filmic Tone Mapping untuk kontras warna sinematik & natural
vec3 acesToneMapping(vec3 color) {
    const float a = 2.51;
    const float b = 0.03;
    const float c = 2.43;
    const float d = 0.59;
    const float e = 0.14;
    return clamp((color * (a * color + b)) / (color * (c * color + d) + e), 0.0, 1.0);
}

float GetCascadeShadowFactor(sampler2DShadow shadowMap, vec4 posLightSpace, float bias, float normalBias)
{
    vec3 projCoords = posLightSpace.xyz / posLightSpace.w;
    projCoords = projCoords * 0.5 + 0.5;

    if (projCoords.x < 0.0 || projCoords.x > 1.0 ||
        projCoords.y < 0.0 || projCoords.y > 1.0 ||
        projCoords.z < 0.0 || projCoords.z > 1.0)
    {
        return 1.0;
    }

    vec3 lightDir = uLight.position;
    float nLen2 = dot(vNormal, vNormal);
    vec3 normal = nLen2 < 1e-10 ? lightDir : vNormal * inversesqrt(nLen2);
    float slope = clamp(1.0 - dot(normal, lightDir), 0.0, 1.0);
    float slopeScale = clamp(normalBias, 0.0, 1.5);
    float activeBias = bias * (1.0 + slope * slopeScale);

    vec2 texelSize = 1.0 / vec2(textureSize(shadowMap, 0));
    float radiusScaled = uShadowSmooth ? clamp(uShadowFilterRadius, SHADOW_MIN_RADIUS, SHADOW_MAX_RADIUS) : SHADOW_MIN_RADIUS;
    float biasedDepth = projCoords.z - activeBias * (1.0 + (radiusScaled - SHADOW_MIN_RADIUS) * 0.25);
    biasedDepth = max(biasedDepth, projCoords.z - (bias * SHADOW_BIAS_GUARD_TEXELS + SHADOW_BIAS_EPSILON));

    if (uShadowSmooth) {
        float phi = interleavedGradientNoise(gl_FragCoord.xy) * SHADOW_TWO_PI;
        float cosPhi = cos(phi);
        float sinPhi = sin(phi);
        float shadow = 0.0;
        for (int i = 0; i < 5; ++i) {
            vec2 offset = vogelDiskSample(i, cosPhi, sinPhi) * texelSize * radiusScaled;
            shadow += texture(shadowMap, vec3(projCoords.xy + offset, biasedDepth));
        }
        return shadow * 0.2;
    } else {
        float shadow = 0.0;
        shadow += texture(shadowMap, vec3(projCoords.xy + vec2(-0.5, -0.5) * texelSize, biasedDepth));
        shadow += texture(shadowMap, vec3(projCoords.xy + vec2( 0.5, -0.5) * texelSize, biasedDepth));
        shadow += texture(shadowMap, vec3(projCoords.xy + vec2(-0.5,  0.5) * texelSize, biasedDepth));
        shadow += texture(shadowMap, vec3(projCoords.xy + vec2( 0.5,  0.5) * texelSize, biasedDepth));
        return shadow * 0.25;
    }
}

float SampleCascadeByIndex(int idx)
{
    if (idx == 0) return GetCascadeShadowFactor(uShadowMap0, vPosLightSpace0, uShadowBias0, uShadowNormalBias0);
    if (idx == 1) return GetCascadeShadowFactor(uShadowMap1, vPosLightSpace1, uShadowBias1, uShadowNormalBias1);
    if (idx == 2) return GetCascadeShadowFactor(uShadowMap2, vPosLightSpace2, uShadowBias2, uShadowNormalBias2);
    if (idx == 3) return GetCascadeShadowFactor(uShadowMap3, vPosLightSpace3, uShadowBias3, uShadowNormalBias3);
    return 1.0;
}

float GetShadowSplitDistance(int idx)
{
    if (idx == 0) return uShadowSplit0;
    if (idx == 1) return uShadowSplit1;
    if (idx == 2) return uShadowSplit2;
    if (idx == 3) return uShadowSplit3;
    return 0.0;
}

float CalculateShadowFactor()
{
    if (!uShadowEnabled || uShadowStrength <= 0.0) return 1.0;
    
    float vViewDepth = abs(oViewPos.z);
    float shadow = 1.0;
    int cascadeCount = uShadowCascadeCount;

    for (int i = 0; i < cascadeCount; i++)
    {
        float splitDist = GetShadowSplitDistance(i);
        float blendRange = clamp(splitDist * SHADOW_BLEND_FRACTION, SHADOW_MIN_BLEND, SHADOW_MAX_BLEND);

        if (vViewDepth < splitDist)
        {
            shadow = SampleCascadeByIndex(i);

            if (i < cascadeCount - 1)
            {
                float blendStart = splitDist - blendRange;
                if (vViewDepth > blendStart)
                {
                    float nextShadow = SampleCascadeByIndex(i + 1);
                    float t = smoothstep(blendStart, splitDist, vViewDepth);
                    shadow = mix(shadow, nextShadow, t);
                }
            }
            else
            {
                float fadeStart = splitDist - blendRange * 2.0;
                if (vViewDepth > fadeStart)
                {
                    float t = smoothstep(fadeStart, splitDist, vViewDepth);
                    shadow = mix(shadow, 1.0, t);
                }
            }
            break;
        }
    }

    return mix(1.0, shadow, uShadowStrength);
}

void main(void)
{
	vec4 finalColor;
	if((uMaterialFlags & 16) == 0)
	{
		finalColor = vec4(oColor.rgb, 1.0) * texture(uTexture, oUv);
	}
	else
	{
		finalColor = vec4(oColor.rgb, 1.0) * vec4(texture(uTexture, oUv).xyz, 1.0);
	}

	if((uMaterialFlags & 1) == 0 && (uMaterialFlags & 4) == 0)
	{
		finalColor.rgb *= uBrightness;
	}
	
	finalColor.a *= uOpacity;

	if(uAlphaToCoverage)
	{
		finalColor.a = (finalColor.a - 0.5) / max(fwidth(finalColor.a), 0.0001) + 0.5;
		finalColor.a = clamp(finalColor.a, 0.0, 1.0);
		if(finalColor.a <= 0.0) discard;
	}

	if(uAlphaTest.x == 513)
	{
		if(finalColor.a >= uAlphaTest.y) discard;
	}
	else if(uAlphaTest.x == 514)
	{
		if(!(abs(finalColor.a - uAlphaTest.y) < 0.00001)) discard;
	}
	else if(uAlphaTest.x == 516)
	{
		if(finalColor.a <= uAlphaTest.y) discard;
	}
		
	float shadow = CalculateShadowFactor();
	
	if ((uMaterialFlags & 1) == 0 && (uMaterialFlags & 4) == 0)
	{
		vec3 normal = normalize(vNormal);
		vec3 viewDir = normalize(-oViewPos.xyz);

		// 1. Hemisphere Ambient (Pantulan langit biru dari atas, pantulan tanah hangat dari bawah)
		float hemiFactor = normal.y * 0.5 + 0.5;
		vec3 groundBounce = vec3(0.18, 0.16, 0.14);
		vec3 skyBounce = vec3(0.26, 0.30, 0.38);
		vec3 hemiLight = mix(groundBounce, skyBounce, hemiFactor) * uBrightness;

		// 2. Bayangan realistis dengan sedikit tint kebiruan atmosfer (tidak hitam pekat)
		vec3 shadowTint = mix(vec3(0.32, 0.36, 0.44), vec3(1.05, 1.02, 0.96), shadow);

		// 3. Rim Light halus pada pinggiran bodi kereta & rel untuk efek metalik/kaca
		float fresnel = pow(1.0 - max(dot(normal, viewDir), 0.0), 4.0);
		vec3 rimLight = uLight.diffuse * fresnel * 0.18 * shadow;

		vec3 totalLighting = (oLightResult.rgb * shadowTint) + (hemiLight * 0.45) + rimLight;
		finalColor.rgb *= totalLighting;
		finalColor.a *= oLightResult.a;
	}
	else
	{
		finalColor *= oLightResult;
	}

	// Terapkan ACES Tone Mapping & sedikit vibrance agar warna tekstur lebih hidup
	finalColor.rgb = acesToneMapping(finalColor.rgb * 1.12);
	
	// Atmospheric Fog yang lebih mulus
	float fogFactor = 1.0;
	if (uIsFog)
	{
		float dist = length(oViewPos.xyz);
		if(uFogIsLinear)
		{
			fogFactor = clamp((uFogEnd - dist) / max(uFogEnd - uFogStart, 0.001), 0.0, 1.0);
			fogFactor = smoothstep(0.0, 1.0, fogFactor);
		}
		else
		{
			float f = uFogDensity * dist;
			fogFactor = exp(-(f * f));
		}
	}

	fragColor = vec4(mix(uFogColor, finalColor.rgb, fogFactor), finalColor.a);
}
