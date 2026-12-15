#version 300 es
precision highp float;

layout(location = 0) in vec3 iPosition;
layout(location = 2) in vec2 iUv;

uniform mat4 uLightSpaceMatrix;
uniform mat4 uModelMatrix;
uniform mat4 uCurrentTextureMatrix;

out vec2 vUv;

void main()
{
    vUv = (uCurrentTextureMatrix * vec4(iUv, 1.0, 1.0)).xy;
    gl_Position = uLightSpaceMatrix * uModelMatrix * vec4(iPosition, 1.0);
}
