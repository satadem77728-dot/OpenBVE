#version 300 es
precision highp float;

uniform vec4 uObjectId;
out vec4 fragColor;

void main(void)
{
	fragColor = uObjectId;
}
