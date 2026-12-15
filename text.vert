#version 300 es
precision highp float;

layout(location = 0) in vec3 iPosition;
layout(location = 2) in vec2 iUv;
layout(location = 3) in vec4 iColor;

uniform mat4 uCurrentProjectionMatrix;
uniform mat4 uCurrentModelViewMatrix;

out vec2 oUv;
out vec4 oColor;

void main(void)
{
	gl_Position = uCurrentProjectionMatrix * uCurrentModelViewMatrix * vec4(iPosition, 1.0);
	oUv = iUv;
	oColor = iColor;
}
