@echo off
title PRONTO - Painel Admin Local
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$htmlPath = Join-Path '%~dp0' 'index.html';" ^
  "$listener = New-Object System.Net.HttpListener;" ^
  "$listener.Prefixes.Add('http://127.0.0.1:8787/');" ^
  "$listener.Start();" ^
  "Start-Process 'http://127.0.0.1:8787/';" ^
  "Write-Host 'Painel PRONTO rodando em http://127.0.0.1:8787/ (mantenha esta janela aberta enquanto usa o painel)' -ForegroundColor Cyan;" ^
  "while ($listener.IsListening) {" ^
  "  $ctx = $listener.GetContext();" ^
  "  $bytes = [System.IO.File]::ReadAllBytes($htmlPath);" ^
  "  $ctx.Response.ContentType = 'text/html; charset=utf-8';" ^
  "  $ctx.Response.ContentLength64 = $bytes.Length;" ^
  "  $ctx.Response.OutputStream.Write($bytes, 0, $bytes.Length);" ^
  "  $ctx.Response.OutputStream.Close();" ^
  "}"
