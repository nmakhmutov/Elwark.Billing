{{- define "billing.environment" -}}
{{- $values := .values -}}
{{- if not (has $values.environment (list "Production" "Staging")) -}}
{{- fail "environment must be Production or Staging" -}}
{{- end -}}
{{- if and $values.fakeEnabled (ne $values.environment "Staging") -}}
{{- fail "FakeProvider is only available in Staging" -}}
{{- end -}}
- name: DOTNET_ENVIRONMENT
  value: {{ $values.environment | quote }}
- name: Billing__Providers__Fake__Enabled
  value: {{ $values.fakeEnabled | quote }}
- name: Billing__Identity__Authority
  value: {{ required "identityAuthority is required" $values.identityAuthority | quote }}
- name: ConnectionStrings__PostgreSQL
  valueFrom:
    secretKeyRef:
      name: {{ required "Database secret is required" .secret | quote }}
      key: ConnectionStrings__PostgreSQL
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
