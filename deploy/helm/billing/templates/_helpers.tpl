{{- define "billing.hostEnvironment" -}}
{{- if not (has .environment (list "Production" "Staging")) -}}
{{- fail "environment must be Production or Staging" -}}
{{- end -}}
- name: DOTNET_ENVIRONMENT
  value: {{ .environment | quote }}
{{- end }}

{{- define "billing.environment" -}}
{{- $values := .values -}}
{{- if and $values.fakeEnabled (ne $values.environment "Staging") -}}
{{- fail "FakeProvider is only available in Staging" -}}
{{- end -}}
{{ include "billing.hostEnvironment" $values }}
- name: Billing__Providers__Fake__Enabled
  value: {{ $values.fakeEnabled | quote }}
- name: Billing__Identity__Authority
  value: {{ required "identityAuthority is required" $values.identityAuthority | quote }}
- name: ConnectionStrings__PostgreSQL
  valueFrom:
    secretKeyRef:
      name: {{ required "Database secret is required" .secret | quote }}
      key: ConnectionStrings__PostgreSQL
- name: Persistence__RootCertificatePem
  valueFrom:
    secretKeyRef:
      name: {{ .secret | quote }}
      key: Persistence__RootCertificatePem
{{- end }}

{{- define "billing.worker" -}}
{{- $endpoint := required "identityTokenEndpoint is required" .Values.identityTokenEndpoint -}}
{{- if not (hasPrefix "https://" $endpoint) -}}
{{- fail "identityTokenEndpoint must be an HTTPS URL" -}}
{{- end -}}
{{- $secret := required "workerSecret is required" .Values.workerSecret -}}
- name: MachineTokens__Endpoint
  value: {{ $endpoint | quote }}
- name: MachineTokens__ClientSecret
  valueFrom:
    secretKeyRef:
      name: {{ $secret | quote }}
      key: MachineTokens__ClientSecret
- name: Maintenance__Endpoint
  value: {{ printf "https://%s-api:8081" .Release.Name | quote }}
- name: Maintenance__RootCertificatePem
  valueFrom:
    secretKeyRef:
      name: {{ $secret | quote }}
      key: Maintenance__RootCertificatePem
      optional: true
{{- end }}

{{- define "billing.delivery" -}}
{{- $endpoint := required "identityTokenEndpoint is required" .identityTokenEndpoint -}}
{{- if not (hasPrefix "https://" $endpoint) -}}
{{- fail "identityTokenEndpoint must be an HTTPS URL" -}}
{{- end -}}
- name: MachineTokens__Endpoint
  value: {{ $endpoint | quote }}
- name: MachineTokens__ClientSecret
  valueFrom:
    secretKeyRef:
      name: {{ required "apiSecret is required to deliver events" .apiSecret | quote }}
      key: MachineTokens__ClientSecret
{{- end }}

{{- define "billing.security" -}}
allowPrivilegeEscalation: false
readOnlyRootFilesystem: true
runAsNonRoot: true
capabilities:
  drop: ["ALL"]
seccompProfile:
  type: RuntimeDefault
{{- end }}
