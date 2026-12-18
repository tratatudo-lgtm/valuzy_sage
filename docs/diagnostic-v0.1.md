# Valuzy Sage Diagnostic 0.1

## Âmbito
Inventário local de indícios de instalação do Sage 50c. Não é uma confirmação da compatibilidade. Aplicação Windows Forms x86 para .NET Framework 4.8, sem DLLs Sage e sem dependências externas. Não precisa de instalação permanente, mas precisa do runtime .NET Framework 4.8 no Windows.

- Consulta exclusivamente entradas de desinstalação Sage 50c/50cloud no registo HKLM/HKCU (32/64 bits).
- Pesquisa nomes candidatos S50cAPI e GesAPIInterfaces com sufixos numéricos apenas nas localizações de instalação identificadas e, opcionalmente, numa pasta de instalação escolhida.
- Limita a pesquisa a 20 raízes, 150 diretórios, 4000 entradas e dois níveis de subpastas. Recusa unidades de rede, caminhos UNC, raiz do disco e pontos de reanálise. Não pesquisar pastas de dados ou empresas.
- Lê metadados de versão de DLLs candidatas; não carrega bibliotecas, não inicializa COM, não consulta Sage ou SQL.
- Relatório apenas com versões numéricas, nomes candidatos, arquitetura, contagens e estados. Não inclui nomes de utilizador, máquina, caminhos, empresas, documentos ou credenciais. Não envia dados. Guardar explicitamente com nome novo numa pasta local e rever antes de partilhar.
- Um resultado negativo é inconclusivo: nomes e localizações podem variar. A edição/build instalado, licença API e compatibilidade real devem ser confirmados com o informático.

## Compilar no Windows (máquina de desenvolvimento)
Com Visual Studio/MSBuild e targeting pack .NET Framework 4.8 já disponíveis e autorizados (não contratar licenças):
```powershell
msbuild src\Valuzy.Sage.Diagnostic\Valuzy.Sage.Diagnostic.csproj /restore /p:Configuration=Release /p:Platform=x86
```
O executável encontra-se em bin/x86/Release/net48 ou bin/Release/net48, conforme a configuração MSBuild. Usar o caminho efetivamente produzido. Não distribuir até rever e testar o binário.

## Teste automatizado sem Sage
```powershell
$p = Start-Process -FilePath ".\Valuzy-Sage-Diagnostic.exe" -ArgumentList "--self-test" -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "Self-test falhou: $($p.ExitCode)" }
```
Executar na pasta do binário. Testa deteção de nomes, versões, recusa de caminhos remotos/relativos e relatório inconclusivo. Não inicializa Sage. Código 0 = passou, 1 = falhou, 2 = argumento inválido.

## Validação manual antes de entregar
1. Windows sem Sage: abrir, iniciar, confirmar resultado inconclusivo e ausência de dados pessoais.
2. Windows de teste autorizado: selecionar pasta Sage, pesquisar, comparar nomes e metadados com os ficheiros reais.
3. Testar pasta inacessível, caminho de rede e ponto de reanálise; não devem ser percorridos.
4. Guardar relatório novo; tentar um nome existente e verificar que o conteúdo anterior permanece intacto.
5. Confirmar que não há comunicação de rede, instalação de serviços, alterações ao registo ou escrita no Sage.
6. Confirmar execução como utilizador sem privilégios de administrador; rever eventuais avisos Windows/SmartScreen, não contornar proteções nem desativar antivírus.
7. Só depois de aprovação do informático, preparar fase 0.2: validar licença e Interops do build exato, inicializar COM numa empresa de testes e consultar um cliente, um artigo e uma fatura fictícios. Não emitir documentos.

A v0.1 não executa teste HTTPS nem testa acesso à API. É deliberadamente offline. Sem workflow automático ou novos serviços pagos.
