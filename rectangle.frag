#version 300 es
precision highp float;

in vec2 oUv;
in vec4 oColor;

uniform sampler2D uTexture;
uniform vec4 uColor;
uniform bool uHasTexture;

out vec4 fragColor;

void main(void)
{
	if(uHasTexture)
	{
		fragColor = oColor * uColor * texture(uTexture, oUv);
	}
	else
	{
		fragColor = oColor * uColor;
	}
}
