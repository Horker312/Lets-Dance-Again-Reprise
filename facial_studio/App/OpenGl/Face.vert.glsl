// SPDX-License-Identifier: GPL-3.0-only
// See HOTMAP-NOTICE.md for the Sky Inspector preview techniques adapted here.
#version 330 core
layout(location=0) in vec3 position;
layout(location=1) in vec3 normal;
layout(location=2) in vec2 uv;
layout(location=3) in vec4 color;
layout(location=4) in float eyeParameter;
uniform mat4 modelView, normalMapView, projection;
uniform vec2 uvOffset, uvScale;
uniform vec3 leftEyeCenter, rightEyeCenter;
out vec2 texCoord;
out vec3 viewPosition, viewNormal;
out vec4 vertexColor;
out vec3 eyeDirection;
void main() {
    vec4 v = modelView * vec4(position, 1.0);
    gl_Position = projection * v;
    viewPosition = v.xyz;
    viewNormal = mat3(transpose(inverse(modelView))) * normal;
    eyeDirection = v.xyz - (normalMapView * vec4(mix(leftEyeCenter,rightEyeCenter,eyeParameter),1.0)).xyz;
    texCoord = uv * uvScale + uvOffset;
    vertexColor = color;
}
