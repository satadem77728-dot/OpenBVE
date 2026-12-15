#version 300 es
precision highp float;

in vec2 vUv;

uniform sampler2D uTexture;
uniform float uAlphaCutoff;
uniform bool uHasAlphaTest;

void main()
{
    if (uHasAlphaTest)
    {
        float alpha = texture(uTexture, vUv).a;
        if (alpha < uAlphaCutoff)
            discard;
    }
}
