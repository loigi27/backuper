# Matrix Backup

Aplicativo em C# para Windows.

[Baixar MatrixBackup.exe para Windows 64 bits](https://raw.githubusercontent.com/loigi27/backuper/main/MatrixBackup.exe).
O executável já inclui o .NET. Basta salvar e abrir.

O app localiza o HD pelo nome de volume **Python**,
mesmo se a letra mudar. O painel mostra espaço usado, livre e total. Dê
dois cliques em uma pasta para ver seu conteúdo.

1. Salve o executável em uma pasta fixa no PC, como `%LOCALAPPDATA%\MatrixBackup`.
2. Abra o app, conecte o HD e clique em **Copiar agora** para testar.
3. Marque **Iniciar com o Windows** para ativar o backup automático na sua conta.

O app inicia quando você entra no Windows. Ele espera o tempo que faltar para
10 minutos desde a inicialização do sistema. Se você entrar mais tarde,
ele pode começar logo após o login. Se o HD já estiver conectado na primeira verificação, o backup começa
automaticamente. Se ele estiver desconectado quando chegar a hora do backup,
o app fica em segundo plano e procura o HD a cada cinco segundos. Ao
encontrá-lo, abre uma janela perguntando se você quer fazer o backup.
Escolha **Sim** para copiar ou **Não** para adiar. Se adiar, você pode
usar **Copiar agora** quando quiser.

Fechar a janela mantém o ícone perto do relógio. Para sair de vez, clique com o botão direito no ícone e escolha **Sair**.

O destino é `Matrix Backup\Imagens` e `Matrix Backup\Documentos` dentro do HD.
O app copia arquivos e pastas ausentes. Arquivos já presentes são preservados
mesmo quando o original muda. Links e outros itens especiais são ignorados e
contabilizados como erros. Ao mover o executável, abra pelo novo local e
marque novamente a opção de iniciar com o Windows.

Para compilar no Windows com o SDK do .NET 10, abra um terminal na pasta do projeto:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o .\publicado
```

Para Windows ARM64, substitua `win-x64` por `win-arm64`.
