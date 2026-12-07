# Build protegida do Mirage com EAC

## 1. No PC
Prepare e extraia o kit local na raiz do projeto **uma vez**. Nas próximas builds, dê dois cliques em `Build-Mirage-EAC-Latest.cmd` com o Editor fechado. Ele atualiza a branch `main` sem merge e chama o empacotador. Se quiser compilar exatamente a cópia atual sem puxar nada, use `Build-Mirage-EAC.cmd`. Não coloque a pasta de teste nem a chave EOS no Git.

## 3. Botão no GitHub Actions
Configure uma vez:
1. Use um Windows x64 dedicado a builds e um repositório privado, sem colaboradores não confiáveis. Não exponha esse runner a PRs ou workflows não revisados. Em **Settings → Actions → Runners → New self-hosted runner**, registre o Windows seguindo os comandos da tela e adicione o rótulo **mirage-eac**. Rode sob uma conta sem privilégios de administrador, com licença Unity ativa e acesso apenas aos arquivos necessários. Não use o PC pessoal do dia a dia como runner para código de terceiros.
2. Na mesma conta, instale Unity Hub/editor `6000.3.29f1` com suporte Windows x64, Python 3, Rust MSVC, Visual Studio Build Tools com C++ e [age](https://github.com/FiloSottile/age). Confirme que `py -3`, `cargo` e `age` funcionam. Se a licença Unity for de usuário, execute o runner nessa mesma sessão; não como outro usuário do sistema.
3. Extraia seu kit local em uma pasta separada do checkout (ex.: `C:\Mirage-EAC-Kit`). Ela precisa conter `.eac-local\dist`, `.eac-local\mirage-eos-client.json`, `.eac-local\game.eac` e `Assets\Plugins\MirageLocalEOS`. Defina a variável de ambiente **MIRAGE_EAC_KIT_DIR** dessa conta para a pasta e reinicie o runner. Não publique o kit como artefato.
4. No PC que vai abrir as builds, rode `age-keygen -o mirage-eac-key.txt`. Guarde o arquivo **só no seu PC**. No repositório, em **Settings → Secrets and variables → Actions → Variables**, crie **MIRAGE_EAC_AGE_RECIPIENT** com a chave **pública** `age1…` exibida. Não suba a chave privada.

Agora acesse **Actions → Build Mirage Windows com EAC → Run workflow**, na `main`. O runner precisa estar ligado e online. Baixe o artefato **Mirage-Windows-EAC-teste** e extraia o ZIP externo do GitHub. Use o nome real do arquivo baixado:
```powershell
age -d -i .\mirage-eac-key.txt -o .\Mirage-Windows-EAC.zip .\Mirage-Windows-EAC-ID-TENTATIVA.zip.age
Expand-Archive .\Mirage-Windows-EAC.zip -DestinationPath .\Mirage-Windows-EAC
```

O pacote ainda é **de teste**, não uma release. Na máquina de teste, instale o serviço com `Install-MirageEac.ps1` como administrador se ainda não estiver instalado, depois abra **Entrar com Epic e jogar** pelo launcher. Uma build bem-sucedida não substitui o teste com duas contas no Relay.

O botão já inicia o login. Se a sessão Epic estiver salva pelo SDK, o jogo a reutiliza; senão, conclua pelo navegador oficial. O jogo continua verificando a proteção na sala e o modo aberto não pede conta Epic.
