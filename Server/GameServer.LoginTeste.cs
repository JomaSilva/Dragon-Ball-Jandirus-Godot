using System.Text;
using Godot;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// BANCADA `--loginteste` -- A PORTA DO LOGIN (2026-11-23, o pedido 244 do dono: "Sim, consertar" os dois defeitos antigos do login).
/// O que ela prova e o que esta escrito no `GameServer.PortaDoLogin.cs`; os jogadores entram pela porta (clientes crus), e o servidor
/// e o dedicado de producao.
///
///   L1. DOIS NOMES, O MESMO ARQUIVO. Com a conta dentro (na selecao ou no mundo), a outra grafia do mesmo arquivo e recusada com
///       "essa conta ja esta conectada", antes da conta da senha; pedindo as duas ao mesmo tempo, entra uma so (a conta que existe e a
///       conta nova); livre a conta, a outra grafia entra NELA. As guardas: o mesmo nome em maiusculas, o nome igual de arquivo
///       diferente (o sigma e o sigma final), a conta de outro arquivo que entra, o corpo sem conta, que nao ocupa a conta
///       "sem nome", e a copia viva de conta nula, que nao derruba o login dos outros. CONTRA-EXEMPLO
///       `ContaConectadaSoPeloNomeDeTeste` (o jogo de antes): as duas grafias entram.
///   L2. A CONTA ILEGIVEL. O arquivo cortado, vazio, com `null`, com uma lista, com lixo, com os slots nulos, ou que nao da pra ler
///       naquele instante: o login e recusado com a frase da conta ilegivel, sem pedir a conta da senha, o arquivo fica byte a byte
///       como estava e o aviso que vai pro log diz o arquivo e o motivo (e nao o nome digitado); o mesmo quando o arquivo estraga (ou
///       aparece) com o login em curso; restaurado, a conta volta inteira. CONTRA-EXEMPLO `AccountStore.IlegivelViraNovaDeTeste` (o
///       jogo de antes): entra com qualquer senha e o arquivo e regravado como conta nova, sem o personagem.
///   L3. OS COMANDOS DE ADMIN DIANTE DA CONTA ILEGIVEL (2026-11-24, o pedido 245 do dono: "Sim, ajustar"). O `admin`, `desadmin`,
///       `banir`, `perdoar`, `calar`, `descalar` e `senha` do terminal, os verbos de conta do painel e o `--admin` dizem que o arquivo
///       da conta existe e nao abre -- uma fala so, sem "nao achei conta" nem "a conta nasce no primeiro login" --, o motivo vai so
///       pro log do servidor e nada e gravado; o nome de conta vence a busca por personagem mesmo com o arquivo ilegivel. As guardas:
///       o nome reservado, a conta que nao existe, a conta que abre (pelas tres portas, e no `calar` de quem esta no mundo).
///       CONTRA-EXEMPLO `AccountStore.IlegivelSomeDoAdminDeTeste` (o jogo de antes): "nao achei conta", "a conta nasce no primeiro
///       login", o "ainda nao existe" do `--admin`, e o `banir` que cai na conta de outra pessoa.
///   L4. AS LISTAS DIANTE DO ARQUIVO QUE NAO ABRE (2026-11-24, o pedido 246 do dono: "Sim, mostrar"). O `contas` e o `admins` do
///       terminal e o pacote da lista do painel mostram o arquivo de conta ilegivel, marcado: no terminal no fim da lista, com o
///       motivo; no pacote DEPOIS da lista, sem o motivo -- o que vem antes e byte a byte o pacote de antes, que o cliente de antes
///       le. O log ganha a linha da conta ilegivel uma vez por arquivo e motivo; a pasta e lida uma vez; nada e gravado. As guardas:
///       o arquivo do mundo continua fora das tres, e o que abre sem nome de conta e o SOLTO (de nome que conta nenhuma abre)
///       continuam fora do `admins`, do pacote e do log (no `contas` eles saem a parte: a L6); o de nome com
///       maiuscula e marcado quando o login o enxerga neste disco; o corpo sem conta nao poe ninguem no `sem_nome`; a ordem nao
///       depende da pasta; e sem arquivo de conta ilegivel o `admins`, o pacote e as linhas de conta do `contas` sao os de antes.
///       CONTRA-EXEMPLO `AccountStore.IlegivelSomeDasListasDeTeste` (o jogo de antes): a conta some das tres. O lado do CLIENTE (o
///       leitor do pacote e a linha desenhada) e do robo `--diagadmin`.
///   L5. O AVISO ANTIGO DA VARREDURA (2026-11-24, o pedido 247 do dono: "Sim, calar"). As tres listas nao escrevem mais na saida de
///       erro do processo o `[store] conta ilegivel` de cada arquivo que a varredura nao le (a bancada captura a saida de erro de
///       verdade) -- e continuam marcando o arquivo e mandando a linha da conta ilegivel pro log. CONTRA-EXEMPLO
///       `AccountStore.AvisoACadaListaDeTeste` (o jogo de antes): cada lista repete o aviso de cada arquivo. E AS OUTRAS VARREDURAS
///       (2026-11-24, o pedido 248: "Sim, uma vez") avisam UMA VEZ por arquivo e motivo: a segunda, a busca por nome de personagem
///       e a das contas que citam um texto nao repetem; consertado e estragado de novo, com outro motivo, ou apagado e posto de
///       novo, o aviso volta. A guarda: o `Carregar` de uma conta avisa a cada chamada. CONTRA-EXEMPLO
///       `AccountStore.AvisoACadaVarreduraDeTeste` (o jogo de antes): toda varredura repete o aviso de cada arquivo.
///   L6. O `contas` MOSTRA O ARQUIVO SOLTO E O SEM NOME (2026-11-25, o pedido 249 do dono: "Sim, mostrar"). O `contas` do terminal, e
///       so ele, mostra marcados e no fim -- depois dos arquivos de conta que nao abrem -- os que nao sao conta ilegivel e nao tinham
///       sinal nenhum: `[SEM NOME]`, o arquivo de conta que abre sem nome de conta dentro (`{}`, `"Conta": null`); `[SOLTO]`, o de
///       nome que conta nenhuma abre -- com o motivo quando nao abre, dizendo que abre sem nome, ou que traz uma conta dentro; e
///       `[OUTRO NOME]`, o arquivo de conta que traz dentro a conta de outro arquivo. A linha da copia saudavel (o solto e o de
///       outro nome que trazem uma conta) diz se o arquivo do nome dessa conta esta ou NAO esta na pasta. E (2026-11-25, o pedido
///       250 do dono: "Sim, tirar") A COPIA SAUDAVEL NAO SAI MAIS COMO CONTA nas tres listas -- nem no `contas`, nem no `admins`
///       (a marca de administradora dela nao vale), nem no pacote do painel.
///       CONTRA-EXEMPLO `AccountStore.CopiaSaudavelSaiComoContaDeTeste` (o jogo de antes): tres linhas da mesma conta, e a conta
///       dada como administradora pela marca da copia. O lado do CLIENTE (a lista e o cartao) e do robo `--diagadmin`. O
///       cabecalho conta o grupo; nada vai
///       pro log nem pra saida de erro; nada e gravado; so o que ficou de fora e aberto de novo; a ordem nao depende da pasta; o
///       nome do arquivo, o motivo e a conta de dentro perdem o caractere de controle; e o "nao abre" segue o que a loja respondeu,
///       e nao o texto do motivo. As guardas: os arquivos a parte nao mexem no `admins` nem no pacote do painel
///       (que tambem nao abrem o solto de novo); o arquivo saudavel de nome com maiuscula sai a parte so onde o login nao o abre;
///       sem nenhum desses arquivos o `contas` e o de antes; e o arquivo que muda entre a leitura da varredura e a reabertura (abre
///       com nome, ou sai da pasta) nao sai marcado. CONTRA-EXEMPLO `AccountStore.SoltoESemNomeForaDoContasDeTeste` (o jogo de
///       antes): os arquivos em lugar nenhum.
///   L7. A COPIA NAO E CONTA PRA QUEM GRAVA DE VOLTA (2026-11-25, o pedido 251 do dono: "Sim, consertar"). Varredura nenhuma le a
///       copia saudavel como conta (a L6z): com uma copia VELHA da conta na pasta, a reciclagem de vaga e a faxina da subida nao a
///       gravam por cima do arquivo de verdade (a conta e a copia ficam byte a byte como estavam), e a busca por nome de personagem
///       dos comandos de admin acha a conta uma vez, sem empate. CONTRA-EXEMPLO `AccountStore.CopiaSaudavelSoSaiDasListasDeTeste`
///       (o jogo de antes): o arquivo da conta de verdade e regravado com o conteudo da copia, e a busca empata. O "descalar
///       todos" do painel, que grava do mesmo jeito, tambem e medido. A bancada nao roda gravador nenhum se a pasta tiver copia
///       saudavel de mais alguem. SEM REGUA na L7: a conta do unico administrador (a marca da copia deixou de contar) e os
///       outros leitores da pasta (o campeao da limpeza, as sagas, a previa da limpeza), que so leem.
///   L8. O COMANDO DE ADMIN DIZ QUANDO A CONTA QUE PROCUROU ESTA NUMA COPIA (2026-11-25, o pedido 252 do dono: "Sim, avisar"). Com
///       o arquivo da conta RENOMEADO (so a copia na pasta), o terminal, o painel e o `--admin` dizem, depois do "nao achei", o
///       arquivo que traz a conta e que o arquivo dela nao esta na pasta -- pelo nome da conta (em qualquer grafia) ou pelo de um
///       personagem dela --, o `admin` do terminal sem o "a conta nasce no primeiro login", e nada e mexido no disco. E O COMANDO
///       NAO ESCOLHE entre a copia e outra conta: quando o nome digitado casa com a copia (o nome da conta dela, ou um personagem
///       dela) e tambem e de um personagem de outra conta, ele nao cai nessa outra (caia, desde o pedido 251) -- diz as duas
///       coisas e nao faz nada. A conta com alguem NO MUNDO tem outro fim de frase (a proxima gravacao recria o arquivo), tambem
///       no `calar` de quem esta na tela; com alguem so na tela de selecao, nao. As guardas: com o arquivo da conta na pasta nao
///       ha frase (e o empate de duas contas e o de sempre); a conta que nao existe em lugar nenhum tem as respostas de sempre; o
///       `--admin` nao procura personagem; a copia de nome RESERVADO dentro e o arquivo sem nome de conta nao sao ditos; o nome
///       entre espacos casa e o vazio nao; os nomes que vem do disco saem cortados e sem caractere de controle. CONTRA-EXEMPLOS: o
///       `AccountStore.CopiaNaoEDitaDeTeste` (o jogo de antes: so o "nao achei" e o "entre uma vez no servidor com ela") e o
///       `AccountStore.CopiaPerdeProPersonagemDeTeste` (o jogo do 251: o comando cai na conta da dona do personagem). As reguas que
///       pedem arquivo de nome delicado (a conta "sem nome", o arquivo sem conta) rodam numa PASTA A PARTE, so da bancada.
///   L9. A PORTA DIZ QUEM PASSA (2026-12-09, os pedidos 351 e 358 do dono: "ao entrar no server tem um aviso com a conta e ao entrar com
///       personagem tb", e quando ele sai). Com um jogador no mundo (o OLHO, o unico), um NPC ao lado dele e a vizinha na tela de
///       selecao: a conta que loga (pela outra grafia do arquivo) e anunciada com o nome que o arquivo guarda, "conta entrou no
///       servidor."; o personagem que entra, "conta entrou no jogo com personagem."; o que sai do jogo, "conta (personagem) saiu do
///       jogo."; e quem cai da tela de selecao, "conta saiu do servidor." -- cada linha lida uma vez pelo olho e ENTREGUE so a ele (nem
///       a quem passa, nem ao NPC, nem a vizinha, que nao le nada). O login recusado (a senha errada, a conta ja conectada) e a conta
///       sem nome (o arquivo com a conta nula) sao calados; o personagem de nome com quebra de linha, os separadores de linha e de
///       paragrafo e o caractere que vira o texto sai com '?' no lugar de cada um; as quatro linhas tem ingles no dicionario do disco; e
///       a parada do servidor, que derruba todo mundo de uma vez, e calada (por ultimo: ela derruba os clientes da bancada). Os
///       contra-exemplos sao os mutantes do ciclo, no `GameServer.PortaDoLogin.cs` e no `GameServer.cs`.
///   L10. O LIMITE DE CRIACAO (2026-12-11, o pedido 371 do dono: "cada conta pode so criar 3 personagens a cada 1hora", "a nao ser
///       adm"). Roda ANTES da L9 (a parada da L9j fica por ultimo), com a chave da familia ligada (`LimiteDeCriacaoNaBancadaDeTeste`) e
///       o relogio do servidor cravado em minutos desde um marco. Tres criacoes em 20 minutos entram, e o instante de cada uma vai pro
///       arquivo da conta; apagado um personagem, a quarta e recusada com a frase do limite e os minutos que faltam -- ninguem nasce e
///       nada se gasta (a garantia de classe rara do admin fica na copia viva e no arquivo) --, e a frase tem ingles no dicionario do
///       disco; passada a hora da mais velha a criacao entra, a janela e corrida (a seguinte espera a segunda mais velha), e com quatro
///       na janela a espera e ate sobrarem duas. A conta marcada administradora (pelo `admin` do terminal) e quem hospeda (a prova de
///       anfitriao no aperto de mao) criam quatro seguidas, e as quatro vao pro arquivo. O portao do processo nas duas pontas: no jogo de
///       verdade o limite vale sem chave nenhuma; numa bancada, sem a chave, a criacao nao tem limite. A lista nula de um arquivo mexido
///       a mao nao estoura a criacao, e a conta gravada antes deste pedido (sem o campo) cria e ganha o campo. A familia devolve o
///       relogio e a prova de anfitriao como os achou. Os contra-exemplos sao os mutantes do ciclo, no `GameServer.CriacaoRecusada.cs`,
///       no `GameServer.cs`, no `CharacterStore.cs` e no `lingua-en.json`. SEM REGUA na L10: a tela do cliente (a criacao reabre com a
///       frase pelo caminho de toda recusa da criacao, `Boot.RecusaDaCriacao.cs`). (2026-12-11, o pedido 371) O filho e o renascido do
///       Enma ficam FORA do limite: quem os mede e a L12. (2026-12-11, o pedido 382)
///   L11. A MARCA DA CLASSE QUE O ADMIN GARANTE (2026-12-11, o pedido 372 do dono: "a nao ser q um adm force alguem a ter classe rara e
///       a pessoa escolha saiyajin, ai por ser coisa de adm libera ter mais um lssj"). Roda depois da L10 e antes da L9, numa conta NOVA
///       (so dela), com a vaga unica do LSSJ e do Corrupted Majin fechada (o portao das bancadas: a marca nao depende dela). Tudo pelo
///       caminho de producao: a conta nasce no login, a garantia vem pela funcao do verbo `admin_classe_rara`, a criacao e o `CreateChar`
///       (o cliente cru, pela porta) e a saida do mundo e o `Drop` de sempre (o `Persistir`). O personagem que nasce da garantia (o Human
///       com a classe mais rara) sai MARCADO no arquivo da conta (`ClasseRaraDoAdmin`), e a garantia se gasta; o controle, a criacao
///       seguinte na mesma conta, sem a garantia, sai sem a marca. Os contra-exemplos sao os mutantes do ciclo, no `GameServer.cs` e no
///       `CharacterStore.cs`. (2026-12-11, o pedido 372)
///   L12. O FILHO E O RENASCIDO DO ENMA FICAM FORA DO LIMITE (2026-12-11, o pedido 382 do dono: "Esses ficam de fora", a resposta a
///       pergunta do fecho do 371). Roda depois da L11 e antes da L9, numa conta NOVA (so dela), com a chave do limite ligada so nela e o
///       relogio de verdade. Tres criacoes comuns enchem a janela e a quarta e recusada; o personagem da vaga 2 reencarna pelo Enma (o
///       apagar pra sempre com o eco que o `EnmaReencarnar` monta) e a criacao seguinte ENTRA, nasce com o eco e a lista da janela no
///       arquivo da conta continua a mesma; com um bebe a caminho na fila, a criacao que aceita nascer dele ENTRA, nasce bebe e a lista
///       continua a mesma; a criacao comum seguinte continua recusada (e a ficha que se diz de filho sem bebe nenhum tambem); e, com o
///       botao de bancada que ignora o eco, o personagem da vaga 3 reencarna e a criacao seguinte continua fora (o renascido e quem tem o
///       eco na conta). Os contra-exemplos sao os mutantes do ciclo, no `GameServer.cs`. (2026-12-11, o pedido 382)
///   SEM REGUA: a ida das linhas ao log (a bancada le as propriedades que guardam a linha da conta ilegivel e a do "ainda nao
///   existe" do `--admin`, escritas pelo mesmo comando que as manda); na L4 e na L6, o lado do LINUX da pergunta "alguma conta abre
///   este arquivo" (la o nome com maiuscula e arquivo solto: a bancada roda no Windows, onde ele e de conta); e, na L6, quem esta
///   DENTRO da conta do arquivo sem nome (a copia viva dela nao tem nome de conta: a lista nao tem como dizer [online]).
///   E, na L9: as saidas do mundo que nao sao a do proprio cliente (o kick, o ban, a absorcao do Namekuseijin, a reencarnacao pelo Enma
///   -- todas passam pelo mesmo `Drop`, que a L9d mede pela queda do cliente), o `Entrar` que estoura antes de por o corpo no `_byPeer`
///   (a conta disse que entrou no servidor e nao dira que saiu), e a tela do cliente em ingles (a L9i usa o tradutor do Core que ela usa).
///
///     Godot --headless --path . --server --port 13160 --loginteste
/// Placar: `[login] ================ N OK, M FALHA(S) ================`.
/// </summary>
public partial class GameServer
{
	private bool _lgnRodando, _lgnJaRodou;
	private int _lgnOk, _lgnFalhou;

	// AS CONTAS DA BANCADA. O login le o nome com teto de 24 letras: nenhuma passa disso.
	private const string LgnGravada = "bancada_login_dupla_";      // a grafia com que a conta nasce
	private const string LgnGrafia = "bancada_login_dupla!";       // outra grafia do MESMO arquivo
	private const string LgnGritada = "BANCADA_LOGIN_DUPLA_";      // o mesmo nome, em maiusculas
	private const string LgnVizinha = "bancada_login_dupla2";      // outro arquivo
	private const string LgnNovaA = "bancada_login_nova_";
	private const string LgnNovaB = "bancada_login_nova!";
	private const string LgnSigma = "bancada_login_σ";        // o sigma
	private const string LgnSigmaFinal = "bancada_login_ς";   // o sigma final: igual pro `OrdinalIgnoreCase`, OUTRO arquivo
	private const string LgnSemNome = "sem nome";                  // o arquivo dela e o `sem_nome`, o mesmo do nome vazio
	private const string LgnNula = "bancada_login_nula";         // a conta que a bancada mexe a mao: `"Conta": null`
	private const string LgnQuebra = "bancada_login_quebra";
	private const string LgnQuebraGrafia = "bancada!login_quebra";   // outra grafia do arquivo dela
	private const string LgnLixo = "bancada_login_lixo";
	private const string LgnBrotou = "bancada_login_brotou";
	private const string LgnNinguem = "bancada_login_ninguem";     // nunca nasce: a conta que os comandos de admin nao acham
	private const string LgnNull = "bancada_login_null";           // (L4) o arquivo que so traz `null`: nao abre como conta
	private const string LgnOca = "bancada_login_oca";             // (L4) o arquivo `{}`: abre, e nao traz nome de conta
	// (L4) o arquivo de conta de nome comprido, 54 letras: maior que o teto de 48 do pacote do painel. Ninguem entra com ela.
	private const string LgnComprida = "bancada_login_copia_de_seguranca_do_arquivo_da_conta_2";
	// (L6) dois arquivos SOLTOS, de nome que conta nenhuma abre (maiusculas, espacos), postos a mao: a copia saudavel (abre e traz uma
	// conta dentro) e um que abre sem nome de conta
	private const string LgnSoltoBom = "Bancada Login COPIA boa", LgnSoltoOco = "Bancada Login COPIA oca";
	// (L6) a copia saudavel de nome que uma conta abre: o arquivo dela traz dentro a conta da prova. Ninguem entra com ela.
	private const string LgnGemea = "bancada_login_gemea";
	// (L8) um nome que a bancada RESERVA (como o `mundo`): nunca e conta nem arquivo -- so o nome de conta escrito dentro de uma copia.
	private const string LgnReservado = "bancada_login_reservado";
	// (L9, 2026-12-09) o olho no mundo, que le as linhas da porta, e a conta do personagem de nome que quebraria a linha
	private const string LgnOlho = "bancada_login_olho", LgnLinha = "bancada_login_linha";
	// (L10, 2026-12-11, o pedido 371) as contas do limite de criacao: a comum, a administradora, a de quem hospeda e a do arquivo mexido
	private const string LgnLimite = "bancada_login_limite", LgnLimiteAdm = "bancada_login_limadm";
	private const string LgnLimiteHost = "bancada_login_limhost", LgnLimiteNula = "bancada_login_limnula";
	// (L11, 2026-12-11, o pedido 372) a conta da marca da classe rara do admin: nasce na L11, cria com a garantia e depois sem ela
	private const string LgnMarca = "bancada_login_marca";
	// (L12, 2026-12-11, o pedido 382) a conta do filho e do renascido do Enma: nasce na L12, enche a janela e cria fora do limite
	private const string LgnFora = "bancada_login_fora";

	private static readonly string[] ContasDaBancadaDoLogin =
		[LgnGravada, LgnVizinha, LgnNovaA, LgnSigma, LgnSigmaFinal, LgnNula, LgnQuebra, LgnLixo, LgnBrotou, LgnNinguem, LgnNull, LgnOca, LgnComprida,
		 LgnGemea, LgnOlho, LgnLinha, LgnLimite, LgnLimiteAdm, LgnLimiteHost, LgnLimiteNula,   // (2026-12-11, o pedido 371) as quatro da L10
		 LgnMarca,   // (2026-12-11, o pedido 372) a da L11
		 LgnFora];   // (2026-12-11, o pedido 382) a da L12

	private void AfirmarLgn(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _lgnOk++; GD.Print($"[login]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _lgnFalhou++; GD.PrintErr($"[login]   FALHA {nome}   [{detalhe}]"); }
	}

	private void ApagarContasDaBancadaDoLogin(bool aSemNomeTambem)
	{
		if (_store == null) return;
		IEnumerable<string> nomes = aSemNomeTambem ? ContasDaBancadaDoLogin.Append(LgnSemNome) : ContasDaBancadaDoLogin;
		foreach (string conta in nomes)
			foreach (string sufixo in new[] { ".json", ".json.tmp" })
				try
				{
					string caminho = Path.Combine(_store.Pasta, AccountStore.NomeDeArquivo(conta) + sufixo);
					if (File.Exists(caminho)) File.Delete(caminho);
				}
				catch (Exception e) { GD.PushWarning($"[login] nao apaguei '{conta}{sufixo}': {e.Message}"); }
	}

	/// <summary>O arquivo que ABRE como JSON e estoura depois, na arrumacao da conta (os slots nulos).</summary>
	private static byte[] SlotsNulosLgn => "{\"Slots\": null}"u8.ToArray();

	/// <summary>O motivo que a linha do log traz entre parenteses, ou vazio. O <paramref name="desfecho"/> e a frase que vem depois dele.</summary>
	private static string MotivoNoAvisoLgn(string aviso, string desfecho = "O login foi recusado")
	{
		const string abre = "nao abre como conta (";
		string fecha = "). " + desfecho;
		int i = aviso.IndexOf(abre, StringComparison.Ordinal), j = aviso.IndexOf(fecha, StringComparison.Ordinal);
		return i >= 0 && j > i ? aviso[(i + abre.Length)..j] : "";
	}

	/// <summary>
	/// (L3) A pasta de saves volta ao que era: o `admin.log` de antes da bancada (ou nenhum) e, se foi ela que pos, sem o `mundo.json` --
	/// e (L4) sem os arquivos que ela pos a mao, de nome que o apagador das contas dela nao alcanca (o solto e o de maiuscula).
	/// </summary>
	private static void DevolverAPastaLgn(string? caminhoDoAdminLog, byte[]? adminLogDeAntes, string? mundoDaBancada, List<string> soltosDaBancada)
	{
		try
		{
			if (caminhoDoAdminLog != null)
			{
				if (adminLogDeAntes != null) File.WriteAllBytes(caminhoDoAdminLog, adminLogDeAntes);
				else if (File.Exists(caminhoDoAdminLog)) File.Delete(caminhoDoAdminLog);
			}
			if (mundoDaBancada != null && File.Exists(mundoDaBancada)) File.Delete(mundoDaBancada);
			foreach (string solto in soltosDaBancada)
				if (File.Exists(solto)) File.Delete(solto);
		}
		catch (Exception e) { GD.PushWarning($"[login] nao devolvi a pasta de saves como estava: {e.Message}"); }
	}

	// =====================================================================
	// O PALCO DO ROBO `--diagadmin` (2026-11-24, o pedido 246): o lado do CLIENTE da lista do painel -- o leitor do pacote e a linha
	// desenhada -- precisa de um arquivo de conta que nao abre na pasta de saves do servidor que ele hospeda.
	// =====================================================================
	/// <summary>
	/// Os DOIS arquivos (sem o `.json`) que o palco poe, em ordem de nome. Dois porque um so nao prova a forma do pacote: com o leitor
	/// pulando um campo, o primeiro ainda sairia certo. Nomes de bancada: conta nenhuma de jogador se chama assim.
	/// </summary>
	internal const string ContaIlegivelDoPalco = "bancada_dadmin_ilegivel", OutraIlegivelDoPalco = "bancada_dadmin_ilegivel2";

	private static byte[] ConteudoDoIlegivelDoPalco => "{\"Conta\": \"bancada_dadmin_ilegivel\", \"Slots\": ["u8.ToArray();

	private readonly List<string> _ilegiveisQueOPalcoPos = [];

	/// <summary>
	/// POE os dois arquivos cortados na pasta de saves. NUNCA ESCREVE POR CIMA: se ja ha um arquivo com o nome, so o adota quando ele e
	/// byte a byte o do palco (a sobra de uma corrida que caiu no meio); senao recusa, e o robo reprova na montagem.
	/// </summary>
	internal bool PorAsContasIlegiveisDoPalco()
	{
		if (_store == null) return false;
		Directory.CreateDirectory(_store.Pasta);
		foreach (string nome in new[] { ContaIlegivelDoPalco, OutraIlegivelDoPalco })
		{
			string caminho = Path.Combine(_store.Pasta, nome + ".json");
			if (!File.Exists(caminho)) File.WriteAllBytes(caminho, ConteudoDoIlegivelDoPalco);
			else if (!File.ReadAllBytes(caminho).AsSpan().SequenceEqual(ConteudoDoIlegivelDoPalco)) return false;
			_ilegiveisQueOPalcoPos.Add(caminho);
		}
		return true;
	}

	/// <summary>TIRA os arquivos -- so os que este palco pos (ou adotou).</summary>
	internal void TirarAsContasIlegiveisDoPalco()
	{
		foreach (string caminho in _ilegiveisQueOPalcoPos)
			try { File.Delete(caminho); }
			catch (Exception e) { GD.PushWarning($"[admin] nao tirei o arquivo de conta ilegivel do palco: {e.Message}"); }
		_ilegiveisQueOPalcoPos.Clear();
	}

	/// <summary>(2026-11-25, o pedido 250) O arquivo (sem o `.json`) da COPIA SAUDAVEL que o palco do robo `--diagadmin` poe.</summary>
	internal const string CopiaSaudavelDoPalco = "bancada_dadmin_copia";

	/// <summary>
	/// (2026-11-25, o pedido 250) POE na pasta de saves uma COPIA SAUDAVEL do arquivo desta conta, com outro nome: os mesmos bytes, a
	/// mesma conta dentro -- o que sobra quando alguem copia um arquivo de conta dentro da pasta. So escreve por cima de um arquivo
	/// com esse nome se ele ja for uma copia desta conta (a sobra de uma corrida que caiu no meio); quem a tira e o
	/// <see cref="TirarAsContasIlegiveisDoPalco"/>, como os outros arquivos do palco.
	/// </summary>
	internal bool PorACopiaSaudavelDoPalco(string conta)
	{
		if (_store == null) return false;
		string dela = Path.Combine(_store.Pasta, AccountStore.NomeDeArquivo(conta) + ".json");
		string copia = Path.Combine(_store.Pasta, CopiaSaudavelDoPalco + ".json");
		if (!File.Exists(dela)) return false;
		if (File.Exists(copia) && !File.ReadAllText(copia).Contains($"\"Conta\": \"{conta}\"", StringComparison.Ordinal)) return false;
		File.WriteAllBytes(copia, File.ReadAllBytes(dela));
		_ilegiveisQueOPalcoPos.Add(copia);
		return true;
	}

	/// <summary>(L4) O pacote da lista do painel como o cliente DE ANTES o le: os bytes, os nomes das contas e onde a lista acaba.</summary>
	private readonly record struct PacoteLgn(byte[] Bytes, List<string> Nomes, int Fim)
	{
		public static PacoteLgn Ler(byte[] bytes)
		{
			var r = new NetDataReader(bytes);
			r.GetByte();   // o tipo do pacote
			int n = r.GetUShort();
			List<string> nomes = [];
			for (int k = 0; k < n; k++)
			{
				nomes.Add(r.GetString(48));
				r.GetBool();
				r.GetBool();
				r.GetBool();
				r.GetString(160);
				r.GetBool();
			}
			return new PacoteLgn(bytes, nomes, r.Position);
		}
	}

	/// <summary>
	/// (L4) O que o pacote traz DEPOIS da lista de contas, lido como o cliente de agora le -- os arquivos que nao abrem, e se o dono esta
	/// no mundo. <paramref name="sobrou"/> = os bytes que ninguem leu.
	/// </summary>
	private static List<(string Arquivo, bool NoMundo)> DepoisDaListaLgn(byte[] bytes, int fim, out int sobrou)
	{
		var r = new NetDataReader(bytes);
		r.SkipBytes(fim);
		List<(string Arquivo, bool NoMundo)> depois = [];
		if (r.AvailableBytes > 0)
		{
			int m = r.GetUShort();
			for (int k = 0; k < m; k++) depois.Add((r.GetString(48), r.GetBool()));
		}
		sobrou = r.AvailableBytes;
		return depois;
	}

	public void RodarBancadaDoLogin(int porta)
	{
		if (_lgnRodando || _lgnJaRodou) return;
		_lgnRodando = _lgnJaRodou = true;
		_lgnOk = _lgnFalhou = 0;
		GD.Print("[login] ================ A PORTA DO LOGIN: O MESMO ARQUIVO E A CONTA ILEGIVEL (dono, 2026-11-23, o pedido 244) ================");

		const string jaConectada = "essa conta ja esta conectada";
		var a = new ClienteCruDeTeste();
		var b = new ClienteCruDeTeste();
		var c = new ClienteCruDeTeste();
		var q = new ClienteCruDeTeste();
		var d = new ClienteCruDeTeste();
		var mesa = new MesaDeClientesCrus(this, porta, a, b, c, q, d);
		var trava = new ManualResetEventSlim(false);
		ServerPlayer? semConta = null;
		bool aSemNomeEMinha = false;
		// (L3) o que a bancada mexe na pasta de saves alem das contas dela: o `admin.log` (volta ao que era) e o `mundo.json` (so se for ela que pos).
		// (L4) ...e os arquivos que ela poe a mao, de nome que o apagador das contas dela nao alcanca.
		string? caminhoDoAdminLog = null, mundoDaBancada = null;
		List<string> soltosDaBancada = [];
		byte[]? adminLogDeAntes = null;
		try
		{
			if (_store == null) { AfirmarLgn("(montagem) o servidor tem onde gravar as contas", false); return; }
			AccountStore loja = _store;
			string Caminho(string conta) => Path.Combine(loja.Pasta, AccountStore.NomeDeArquivo(conta) + ".json");
			static string Ouviu(ClienteCruDeTeste cli) => cli.Slots != null ? "a lista de vagas" : $"\"{cli.Recusa ?? "nada"}\"";

			// A SOBRA DE UMA RODADA CORTADA sai antes. A "sem nome" so se for a da bancada (o nome gravado, a senha dela e nenhum
			// personagem): uma conta de verdade com esse nome nao e apagada -- e a regua dela reprova na montagem.
			ApagarContasDaBancadaDoLogin(aSemNomeTambem: false);
			// (...e os dois soltos da L6, que o apagador acima nao alcanca: a copia saudavel, sobrando, sairia nas listas e nas buscas
			// como mais uma conta da prova, desde a L1)
			foreach (string soltoDaL6 in new[] { LgnSoltoBom, LgnSoltoOco })
				if (File.Exists(Path.Combine(loja.Pasta, soltoDaL6 + ".json"))) File.Delete(Path.Combine(loja.Pasta, soltoDaL6 + ".json"));
			if (loja.Carregar(LgnSemNome) is { Conta: LgnSemNome } sobra && sobra.Slots.All(s => s == null) && sobra.Sal.Length > 0
				&& AccountStore.Confere(sobra, "teste"))
				File.Delete(Caminho(LgnSemNome));

			// QUANTAS COPIAS VIVAS (na selecao ou no mundo) gravam no arquivo desta conta, e quantos corpos dele ha no mundo.
			int CopiasVivas(string conta)
			{
				string arquivo = AccountStore.NomeDeArquivo(conta);
				return _logados.Values.Concat(_contas.Values).Count(v => AccountStore.NomeDeArquivo(v.Conta) == arquivo);
			}
			int Corpos(string conta)
			{
				string arquivo = AccountStore.NomeDeArquivo(conta);
				return _players.Values.Count(p => p.Conta.Length > 0 && AccountStore.NomeDeArquivo(p.Conta) == arquivo);
			}

			// QUEM O SERVIDOR TEM DENTRO (na selecao, no mundo ou com o login em curso), pelo par deste cliente.
			bool Dentro(ClienteCruDeTeste cli)
			{
				int portaDele = cli.PortaLocal;
				return _logados.Keys.Any(p => p.Port == portaDele) || _contas.Keys.Any(p => p.Port == portaDele)
					   || _loginsEmCurso.Keys.Any(p => p.Port == portaDele);
			}
			// QUEM SAI, SAI INTEIRO: o cliente leu a queda e o servidor ja rodou o `Drop` do par dele.
			bool Sai(params ClienteCruDeTeste[] quem)
			{
				foreach (ClienteCruDeTeste cli in quem) cli.Sair();
				return mesa.Bombeia(() => quem.All(cli => !cli.Conectado && !Dentro(cli)), 5000);
			}
			// CADA PEDIDO COMECA DA PORTA: o `Login` ignora o par que ja esta dentro, entao quem um passo anterior deixou dentro (so
			// acontece com o jogo errado) sai antes -- um defeito reprova a regua dele e nao arrasta as seguintes.
			bool NaPorta(ClienteCruDeTeste cli) => (!Dentro(cli) || Sai(cli)) && (cli.Conectado || mesa.Entra(cli));
			// O LOGIN PELA PORTA: manda o login e espera a resposta (a lista de vagas ou a recusa).
			bool Responde(ClienteCruDeTeste cli, string conta, string senha = "teste")
			{
				if (!NaPorta(cli)) return false;
				cli.Login(conta, senha);
				return mesa.Bombeia(() => cli.Slots != null || cli.Recusa != null, 5000);
			}
			bool EntraNoMundo(ClienteCruDeTeste cli, string? nomeNovo)
			{
				if (nomeNovo != null) cli.CriarPersonagem(0, FichaDeClienteCru(nomeNovo));
				else cli.EscolherSlot(0);
				return mesa.Bombeia(() => cli.NoMundo || cli.Recusa != null, 8000) && cli.NoMundo;
			}

			// A CONTA DA SENHA SEGURA PELA BANCADA (uma tarefa na frente da fila de senhas, que so acaba quando a bancada solta): o
			// que acontece entre o pedido e a conta pronta fica na mao dela. O mesmo recurso da `--cargateste`.
			void Segurar()
			{
				trava.Reset();
				_filaDeSenhas = _filaDeSenhas.ContinueWith(_ => trava.Wait(), TaskScheduler.Default);
			}
			bool PedeEFicaEmCurso(ClienteCruDeTeste cli, string conta, string senha = "teste")
			{
				if (!NaPorta(cli)) return false;
				int antes = LoginsEmCursoDeTeste;
				cli.Login(conta, senha);
				return mesa.Bombeia(() => LoginsEmCursoDeTeste > antes, 5000);
			}
			bool SoltarEOuvir(params ClienteCruDeTeste[] quem)
			{
				trava.Set();
				return mesa.Bombeia(() => LoginsEmCursoDeTeste == 0 && quem.All(cli => cli.Slots != null || cli.Recusa != null), 10000);
			}

			// ============================================================ L1) dois nomes, o mesmo arquivo
			GD.Print("[login] -- L1) dois nomes, o mesmo arquivo --");
			AfirmarLgn("(montagem) as duas grafias sao nomes DIFERENTES que abrem o MESMO arquivo",
				!string.Equals(LgnGravada, LgnGrafia, StringComparison.OrdinalIgnoreCase)
				&& AccountStore.NomeDeArquivo(LgnGravada) == AccountStore.NomeDeArquivo(LgnGrafia)
				&& AccountStore.NomeDeArquivo(LgnGravada) != AccountStore.NomeDeArquivo(LgnVizinha),
				$"\"{LgnGravada}\" e \"{LgnGrafia}\" -> {AccountStore.NomeDeArquivo(LgnGrafia)}.json");

			bool aNaSelecao = Responde(a, LgnGravada) && a.Slots != null;
			long senhasAntes = SenhasPedidasDeTeste;
			bool bRespondeu = Responde(b, LgnGrafia);
			AfirmarLgn("L1a. com a conta na TELA DE SELECAO, a outra grafia do mesmo arquivo (com a senha certa) e recusada com \"essa conta ja esta conectada\" -- e ha uma copia viva so",
				aNaSelecao && bRespondeu && b.Slots == null && b.Recusa == jaConectada && CopiasVivas(LgnGravada) == 1,
				$"a primeira ouviu {Ouviu(a)}; a outra grafia ouviu {Ouviu(b)}; copias vivas do arquivo: {CopiasVivas(LgnGravada)}");
			AfirmarLgn("L1b. ...e a recusa sai ANTES da conta da senha: nenhuma conta de senha e pedida por ela",
				bRespondeu && SenhasPedidasDeTeste == senhasAntes, $"contas de senha pedidas: {SenhasPedidasDeTeste - senhasAntes}");

			bool gritou = Responde(b, LgnGritada);
			AfirmarLgn("L1c. (guarda) o mesmo nome em MAIUSCULAS continua recusado, como sempre foi",
				gritou && b.Slots == null && b.Recusa == jaConectada, $"ouviu {Ouviu(b)}");

			bool vizinhaEntrou = Responde(c, LgnVizinha) && c.Slots != null && c.Recusa == null;
			AfirmarLgn("L1d. (guarda) a conta de OUTRO arquivo entra normalmente com a primeira conectada",
				vizinhaEntrou && CopiasVivas(LgnVizinha) == 1, $"ouviu {Ouviu(c)}");
			Sai(c);

			bool aNoMundo = aNaSelecao && EntraNoMundo(a, "Duplo") && Corpos(LgnGravada) == 1;
			bool bDeNovo = Responde(b, LgnGrafia);
			AfirmarLgn("L1e. com o personagem NO MUNDO, a outra grafia tambem e recusada -- um corpo so, uma copia viva so",
				aNoMundo && bDeNovo && b.Slots == null && b.Recusa == jaConectada && CopiasVivas(LgnGravada) == 1 && Corpos(LgnGravada) == 1,
				$"no mundo: {aNoMundo}; a outra grafia ouviu {Ouviu(b)}; copias vivas {CopiasVivas(LgnGravada)}, corpos {Corpos(LgnGravada)}");

			bool aSaiu = Sai(a, b) && Corpos(LgnGravada) == 0 && CopiasVivas(LgnGravada) == 0;
			bool bEntrou = Responde(b, LgnGrafia) && b.Slots is { Count: > 0 } vagasDeB && vagasDeB[0].Ocupado && vagasDeB[0].Nome == "Duplo";
			AfirmarLgn("L1f. com a conta LIVRE, a outra grafia ENTRA nela (a senha e a dela) e ve o personagem que a primeira criou: e a mesma conta, e a copia viva leva o nome gravado",
				aSaiu && bEntrou && CopiasVivas(LgnGravada) == 1 && _logados.Values.Count(v => v.Conta == LgnGravada) == 1,
				$"a primeira saiu: {aSaiu}; a outra grafia ouviu {Ouviu(b)}" + (b.Slots is { Count: > 0 } v0 ? $", vaga 1: '{v0[0].Nome}'" : ""));
			bool aVoltou = Responde(a, LgnGravada);
			AfirmarLgn("L1g. ...e quem entrou pela outra grafia OCUPA a conta: a grafia gravada e recusada",
				bEntrou && aVoltou && a.Slots == null && a.Recusa == jaConectada && CopiasVivas(LgnGravada) == 1, $"ouviu {Ouviu(a)}");
			Sai(a, b);

			Segurar();
			bool pediuA = PedeEFicaEmCurso(a, LgnGravada), pediuB = PedeEFicaEmCurso(b, LgnGrafia);
			bool asDuasEmCurso = LoginsEmCursoDeTeste == 2;
			bool ouviram = SoltarEOuvir(a, b);
			AfirmarLgn("L1h. as duas grafias pedindo AO MESMO TEMPO (as duas contas de senha em curso): a que pediu primeiro entra e a outra e recusada com \"essa conta ja esta conectada\"",
				pediuA && pediuB && asDuasEmCurso && ouviram && a.Slots != null && b.Slots == null && b.Recusa == jaConectada && CopiasVivas(LgnGravada) == 1,
				$"em curso as duas: {asDuasEmCurso}; a primeira ouviu {Ouviu(a)}; a outra {Ouviu(b)}; copias vivas {CopiasVivas(LgnGravada)}");
			Sai(a, b);

			Segurar();
			bool pediuNovaA = PedeEFicaEmCurso(a, LgnNovaA, "senha-da-a"), pediuNovaB = PedeEFicaEmCurso(b, LgnNovaB, "senha-da-b");
			bool ouviramAsNovas = SoltarEOuvir(a, b);
			AccountSave? nascida = loja.Carregar(LgnNovaA);
			AfirmarLgn("L1i. duas grafias criando a MESMA conta nova ao mesmo tempo: a primeira cria e entra, a segunda ouve \"essa conta ja esta conectada\" -- e a conta gravada tem o nome e a senha da primeira",
				pediuNovaA && pediuNovaB && ouviramAsNovas && a.Slots != null && b.Slots == null && b.Recusa == jaConectada
				&& nascida is { Conta: LgnNovaA } && AccountStore.Confere(nascida, "senha-da-a") && !AccountStore.Confere(nascida, "senha-da-b")
				&& CopiasVivas(LgnNovaA) == 1,
				$"a primeira ouviu {Ouviu(a)}; a segunda {Ouviu(b)}; no disco: '{nascida?.Conta ?? "nada"}'");
			Sai(a, b);

			bool aDentro = false, bPassou = false, osDoisNoMundo = false;
			int copiasComDefeito = 0, corposComDefeito = 0;
			ContaConectadaSoPeloNomeDeTeste = true;
			try
			{
				aDentro = Responde(a, LgnGravada) && a.Slots != null;
				bPassou = Responde(b, LgnGrafia) && b.Slots != null;
				copiasComDefeito = CopiasVivas(LgnGravada);
				if (aDentro && bPassou)
				{
					osDoisNoMundo = EntraNoMundo(a, null) & EntraNoMundo(b, null);
					corposComDefeito = Corpos(LgnGravada);
				}
			}
			finally { ContaConectadaSoPeloNomeDeTeste = false; }
			AfirmarLgn("L1j. CONTRA-EXEMPLO (defeito injetado: a conta conectada so pelo nome, o jogo de antes): a outra grafia ENTRA -- duas copias vivas do mesmo arquivo -- a regua REPROVA",
				aDentro && bPassou && copiasComDefeito == 2,
				$"a primeira ouviu {Ouviu(a)}; a outra grafia {Ouviu(b)}; copias vivas do arquivo: {copiasComDefeito}");
			AfirmarLgn("L1k. ...e as duas entram no mundo com o MESMO personagem: dois corpos da mesma conta (a porta pra duplicar item)",
				osDoisNoMundo && corposComDefeito == 2, $"as duas no mundo: {osDoisNoMundo}; corpos de \"Duplo\": {corposComDefeito}");
			Sai(a, b);

			bool sigmas = string.Equals(LgnSigma, LgnSigmaFinal, StringComparison.OrdinalIgnoreCase)
						  && AccountStore.NomeDeArquivo(LgnSigma) != AccountStore.NomeDeArquivo(LgnSigmaFinal);
			bool sigmaDentro = Responde(a, LgnSigma) && a.Slots != null;
			bool finalRespondeu = Responde(b, LgnSigmaFinal);
			AfirmarLgn("L1l. (guarda) dois nomes IGUAIS sem contar maiusculas que abrem arquivos DIFERENTES (o sigma e o sigma final) continuam sem entrar juntos, e a segunda conta nao nasce no disco",
				sigmas && sigmaDentro && finalRespondeu && b.Slots == null && b.Recusa == jaConectada && !File.Exists(Caminho(LgnSigmaFinal)),
				$"nomes iguais e arquivos diferentes: {sigmas}; a segunda ouviu {Ouviu(b)}; o arquivo dela existe: {File.Exists(Caminho(LgnSigmaFinal))}");
			Sai(a, b);

			// O CORPO SEM CONTA: todo NPC tem a conta vazia, e o arquivo do nome vazio e o `sem_nome` -- o mesmo da conta "sem nome".
			// Um corpo so, posto a mao, basta (e fica fora de toda zona): o que se mede e a pergunta do login.
			bool aPastaTemASemNome = File.Exists(Caminho(LgnSemNome));
			semConta = new ServerPlayer
			{
				Id = _nextId++, Peer = null, Name = "Sem Conta da Bancada", Race = "Human", Genero = "Male", Idade = 25,
				Zone = ZoneKey.Interior("BancadaDoLogin", 1), Conta = "", Slot = -1,
				Ficha = new Fighter { Race = "Human", BP = 100 }, Livro = new Jandirus.Core.Skills.SkillBook(),
			};
			_players[semConta.Id] = semConta;
			int semContaNoMundo = _players.Values.Count(p => p.Conta.Length == 0);
			bool semNomeEntrou = false;
			if (!aPastaTemASemNome)
			{
				aSemNomeEMinha = true;
				semNomeEntrou = Responde(c, LgnSemNome) && c.Slots != null;
			}
			AfirmarLgn("L1m. o corpo SEM conta (todo NPC) nao ocupa conta nenhuma: a conta chamada \"sem nome\" entra, mesmo com o arquivo do nome vazio sendo o dela",
				!aPastaTemASemNome && semContaNoMundo >= 1 && AccountStore.NomeDeArquivo("") == AccountStore.NomeDeArquivo(LgnSemNome) && semNomeEntrou,
				aPastaTemASemNome ? "(montagem) a pasta ja tem uma conta `sem_nome` que nao e da bancada: nao mexi nela"
								  : $"corpos sem conta no mundo: {semContaNoMundo}; ouviu {Ouviu(c)}");
			Sai(c);
			_players.Remove(semConta.Id);
			semConta = null;

			// A COPIA VIVA SEM NOME DE CONTA: o arquivo mexido a mao com `"Conta": null` abre (a senha confere) e a copia viva fica com
			// a conta nula. A pergunta do arquivo tem de pular essa copia: sem isso o login SEGUINTE, de qualquer pessoa, estoura dentro
			// do `Login` e fica sem resposta. A conta nasce pela porta, e a bancada so troca o nome dela no arquivo.
			bool nulaCriada = Responde(c, LgnNula) && c.Slots != null && Sai(c);
			byte[] daNula = nulaCriada ? File.ReadAllBytes(Caminho(LgnNula)) : [];
			byte[] comONome = Encoding.UTF8.GetBytes($"\"Conta\": \"{LgnNula}\"");
			int ondeONome = daNula.AsSpan().IndexOf(comONome);
			bool nulaDentro = false, aSeguinteEntrou = false;
			if (ondeONome >= 0)
			{
				File.WriteAllBytes(Caminho(LgnNula), [.. daNula[..ondeONome], .. "\"Conta\": null"u8, .. daNula[(ondeONome + comONome.Length)..]]);
				Responde(c, LgnNula);
				nulaDentro = _logados.Values.Any(v => v.Conta is null);
				aSeguinteEntrou = Responde(d, LgnVizinha) && d.Slots != null;
			}
			AfirmarLgn("L1n. a copia viva SEM NOME DE CONTA (um arquivo mexido a mao, com a conta nula) nao derruba o login dos outros: a conta seguinte entra",
				nulaCriada && ondeONome >= 0 && nulaDentro && aSeguinteEntrou,
				$"a conta nula nasceu pela porta: {nulaCriada}; esta dentro: {nulaDentro}; a seguinte ouviu {Ouviu(d)}");
			Sai(c, d);

			// ============================================================ L2) a conta ilegivel
			GD.Print("[login] -- L2) a conta de arquivo ilegivel --");
			bool criada = Responde(q, LgnQuebra) && q.Slots != null && EntraNoMundo(q, "Quebrado") && Sai(q);
			byte[] boa = criada && File.Exists(Caminho(LgnQuebra)) ? File.ReadAllBytes(Caminho(LgnQuebra)) : [];
			AfirmarLgn("(montagem) a conta da prova esta no disco com um personagem (criada pela porta, gravada na saida)",
				criada && Encoding.UTF8.GetString(boa).Contains("\"Quebrado\""), $"{boa.Length} bytes");
			byte[] cortada = boa[..(boa.Length / 2)];

			// A RECUSA INTEIRA: a frase da conta ilegivel, o arquivo byte a byte como a bancada o deixou, ninguem vivo e nada em curso.
			bool RecusadaEIntacta(ClienteCruDeTeste cli, string conta, byte[] noDisco, string senha = "teste") =>
				Responde(cli, conta, senha) && cli.Slots == null && cli.Recusa == MotivoDaContaIlegivel
				&& File.ReadAllBytes(Caminho(conta)).AsSpan().SequenceEqual(noDisco) && CopiasVivas(conta) == 0 && LoginsEmCursoDeTeste == 0;

			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			long senhasAntesDaQuebra = SenhasPedidasDeTeste;
			string avisoAntes = UltimoAvisoDeContaIlegivel;
			bool recusadaCortada = RecusadaEIntacta(q, LgnQuebra, cortada);
			AfirmarLgn("L2a. a conta cujo arquivo esta CORTADO no meio e recusada com a frase da conta ilegivel -- e o arquivo fica byte a byte como estava",
				recusadaCortada, $"ouviu {Ouviu(q)}; o arquivo tem {new FileInfo(Caminho(LgnQuebra)).Length} bytes (a bancada deixou {cortada.Length})");
			AfirmarLgn("L2b. ...sem pedir a conta da senha", recusadaCortada && SenhasPedidasDeTeste == senhasAntesDaQuebra,
				$"contas de senha pedidas: {SenhasPedidasDeTeste - senhasAntesDaQuebra}");
			string aviso = UltimoAvisoDeContaIlegivel;
			AfirmarLgn("L2c. ...e o aviso que vai pro log do servidor diz o arquivo e o motivo",
				!ReferenceEquals(aviso, avisoAntes) && aviso.Contains(AccountStore.NomeDeArquivo(LgnQuebra) + ".json")
				&& MotivoNoAvisoLgn(aviso).Length > 0, aviso);

			(string Nome, byte[] Bytes)[] estragos =
			[
				("vazio", []),
				("`null`", "null"u8.ToArray()),
				("uma lista", "[]"u8.ToArray()),
				("lixo depois do JSON", [.. boa, .. "}}"u8]),
				("os slots nulos", SlotsNulosLgn),
			];
			int recusados = 0;
			string ouvidos = "", avisoDoNull = "";
			foreach ((string nome, byte[] bytes) in estragos)
			{
				File.WriteAllBytes(Caminho(LgnQuebra), bytes);
				bool ok = RecusadaEIntacta(q, LgnQuebra, bytes);
				if (ok) recusados++;
				if (nome == "`null`") avisoDoNull = UltimoAvisoDeContaIlegivel;
				ouvidos += $" [{nome}: {(ok ? "recusada e intacta" : $"ouviu {Ouviu(q)}, {new FileInfo(Caminho(LgnQuebra)).Length} bytes no disco (eram {bytes.Length})")}]";
			}
			AfirmarLgn("L2d. o mesmo com o arquivo vazio, com `null`, com uma lista no lugar da conta, com lixo depois do JSON e com os slots nulos (abre e estoura depois): recusada, e o arquivo intacto",
				recusados == estragos.Length, ouvidos.Trim());
			AfirmarLgn("L2e. ...e o motivo do `null` vai escrito no log",
				MotivoNoAvisoLgn(avisoDoNull).Contains("`null` no lugar de uma conta"), MotivoNoAvisoLgn(avisoDoNull));

			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			string avisoAntesDaGrafia = UltimoAvisoDeContaIlegivel;
			bool recusadaPelaGrafia = RecusadaEIntacta(q, LgnQuebraGrafia, cortada, "senha-errada");
			string avisoDaGrafia = UltimoAvisoDeContaIlegivel;
			AfirmarLgn("L2f. com a senha ERRADA e por OUTRA GRAFIA do nome a resposta e a mesma (a senha esta dentro do arquivo que nao abre) -- e pro log vai o nome do ARQUIVO, nao o que foi digitado",
				recusadaPelaGrafia && !ReferenceEquals(avisoDaGrafia, avisoAntesDaGrafia)
				&& avisoDaGrafia.Contains(AccountStore.NomeDeArquivo(LgnQuebra) + ".json") && !avisoDaGrafia.Contains("bancada!login"),
				$"ouviu {Ouviu(q)}; no aviso: {(avisoDaGrafia.Contains("bancada!login") ? "o nome DIGITADO" : "so o nome do arquivo")}");

			File.WriteAllBytes(Caminho(LgnQuebra), boa);
			bool trancadaRecusada;
			using (new FileStream(Caminho(LgnQuebra), FileMode.Open, System.IO.FileAccess.Read, FileShare.None))
				trancadaRecusada = Responde(q, LgnQuebra) && q.Slots == null && q.Recusa == MotivoDaContaIlegivel && CopiasVivas(LgnQuebra) == 0;
			string ouviuTrancada = Ouviu(q);
			bool intactaDepoisDaTranca = File.ReadAllBytes(Caminho(LgnQuebra)).AsSpan().SequenceEqual(boa);
			bool entrouSolta = Responde(q, LgnQuebra) && q.Slots is { Count: > 0 } vagasSoltas && vagasSoltas[0].Ocupado && vagasSoltas[0].Nome == "Quebrado";
			AfirmarLgn("L2g. o arquivo que NAO DA PRA LER naquele instante (aberto por outro programa) tambem e recusado e fica intacto -- e, solto, a conta entra inteira, com o personagem",
				trancadaRecusada && intactaDepoisDaTranca && entrouSolta,
				$"trancado: ouviu {ouviuTrancada}; intacto: {intactaDepoisDaTranca}; solto: ouviu {Ouviu(q)}");
			Sai(q);

			Segurar();
			bool pediuQ = PedeEFicaEmCurso(q, LgnQuebra);
			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			bool ouviuQ = SoltarEOuvir(q);
			AfirmarLgn("L2h. o arquivo que ESTRAGA NO MEIO do login (a conta da senha em curso) e recusado com a frase da conta ilegivel, e fica como estragou",
				pediuQ && ouviuQ && q.Slots == null && q.Recusa == MotivoDaContaIlegivel
				&& File.ReadAllBytes(Caminho(LgnQuebra)).AsSpan().SequenceEqual(cortada) && CopiasVivas(LgnQuebra) == 0,
				$"em curso: {pediuQ}; ouviu {Ouviu(q)}");

			byte[] lixo = "isto nao e uma conta"u8.ToArray();
			Segurar();
			bool pediuD = !File.Exists(Caminho(LgnLixo)) && PedeEFicaEmCurso(d, LgnLixo, "senha-do-lixo");
			File.WriteAllBytes(Caminho(LgnLixo), lixo);
			bool ouviuD = SoltarEOuvir(d);
			AfirmarLgn("L2i. o arquivo ilegivel que APARECE no lugar de uma conta nova, com o login dela em curso, nao e gravado por cima: recusada, e ele fica como apareceu",
				pediuD && ouviuD && d.Slots == null && d.Recusa == MotivoDaContaIlegivel
				&& File.ReadAllBytes(Caminho(LgnLixo)).AsSpan().SequenceEqual(lixo) && CopiasVivas(LgnLixo) == 0,
				$"em curso: {pediuD}; ouviu {Ouviu(d)}; no disco: {new FileInfo(Caminho(LgnLixo)).Length} bytes (o lixo tinha {lixo.Length})");
			Sai(d);

			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			bool entrouComDefeito;
			AccountStore.IlegivelViraNovaDeTeste = true;
			try { entrouComDefeito = Responde(q, LgnQuebra, "senha-de-quem-chegou") && q.Slots is { } vagasDoIntruso && vagasDoIntruso.All(v => !v.Ocupado); }
			finally { AccountStore.IlegivelViraNovaDeTeste = false; }
			string ouviuComDefeito = Ouviu(q);
			byte[] regravada = File.ReadAllBytes(Caminho(LgnQuebra));
			AccountSave? aQueFicou = loja.Carregar(LgnQuebra);
			AfirmarLgn("L2j. CONTRA-EXEMPLO (defeito injetado: a conta ilegivel vira \"nao existe\", o jogo de antes): o mesmo login ENTRA com QUALQUER senha, a lista de vagas vem vazia e o arquivo e regravado como conta nova, sem o personagem -- a regua REPROVA",
				entrouComDefeito && !regravada.AsSpan().SequenceEqual(cortada) && !Encoding.UTF8.GetString(regravada).Contains("\"Quebrado\"")
				&& aQueFicou != null && AccountStore.Confere(aQueFicou, "senha-de-quem-chegou") && !AccountStore.Confere(aQueFicou, "teste"),
				$"ouviu {ouviuComDefeito}; o arquivo cortado de {cortada.Length} bytes (a conta boa tinha {boa.Length}) virou um de {regravada.Length}, com a senha de quem chegou");
			Sai(q);

			File.WriteAllBytes(Caminho(LgnQuebra), boa);
			bool voltouInteira = Responde(q, LgnQuebra) && q.Slots is { Count: > 0 } vagasBoas && vagasBoas[0].Ocupado && vagasBoas[0].Nome == "Quebrado";
			AfirmarLgn("L2k. restaurada a copia boa do arquivo, a conta entra inteira, com a senha e o personagem dela", voltouInteira, $"ouviu {Ouviu(q)}");
			Sai(q);

			bool brotou = Responde(d, LgnBrotou, "senha-nova") && d.Slots != null
						  && loja.Carregar(LgnBrotou) is { Conta: LgnBrotou } nova && AccountStore.Confere(nova, "senha-nova");
			Sai(d);
			bool erradaNaBoa = Responde(d, LgnBrotou, "senha-errada") && d.Slots == null && d.Recusa == "senha incorreta";
			AfirmarLgn("L2l. (guarda) a conta que NAO EXISTE continua nascendo no primeiro login, e a senha errada numa conta boa continua \"senha incorreta\"",
				brotou && erradaNaBoa, $"nasceu: {brotou}; com a senha errada ouviu {Ouviu(d)}");

			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			AccountStore.Leitura daCortada = loja.Abrir(LgnQuebra, out AccountSave? aCortada, out string porqueCortada);
			AccountSave? carregadaCortada = loja.Carregar(LgnQuebra);
			File.WriteAllBytes(Caminho(LgnQuebra), SlotsNulosLgn);
			AccountStore.Leitura daMeioAberta = loja.Abrir(LgnQuebra, out AccountSave? aMeioAberta, out string porqueMeioAberta);
			AccountSave? carregadaMeioAberta = loja.Carregar(LgnQuebra);
			File.Delete(Caminho(LgnQuebra));
			AccountStore.Leitura daQueSumiu = loja.Abrir(LgnQuebra, out AccountSave? aQueSumiu, out string porqueSumiu);
			AccountSave? carregadaQueSumiu = loja.Carregar(LgnQuebra);
			File.WriteAllBytes(Caminho(LgnQuebra), boa);
			AccountStore.Leitura daBoa = loja.Abrir(LgnQuebra, out AccountSave? aBoa, out string porqueBoa);
			AfirmarLgn("L2m. (guarda) o `Carregar` de sempre devolve nulo pra conta ilegivel (a cortada, e a que abre e estoura depois) e pra que nao existe, e a conta pra que abre -- e o `Abrir` diz qual das tres",
				daCortada == AccountStore.Leitura.Ilegivel && aCortada == null && porqueCortada.Length > 0 && carregadaCortada == null
				&& daMeioAberta == AccountStore.Leitura.Ilegivel && aMeioAberta == null && porqueMeioAberta.Length > 0 && carregadaMeioAberta == null
				&& daQueSumiu == AccountStore.Leitura.NaoExiste && aQueSumiu == null && porqueSumiu.Length == 0 && carregadaQueSumiu == null
				&& daBoa == AccountStore.Leitura.Lida && aBoa is { Conta: LgnQuebra } && porqueBoa.Length == 0 && loja.Carregar(LgnQuebra)?.Slots[0]?.Nome == "Quebrado",
				$"cortada: {daCortada}; a que abre e estoura depois: {daMeioAberta}, conta {(aMeioAberta == null && carregadaMeioAberta == null ? "nula" : "MEIO MONTADA")}; sem arquivo: {daQueSumiu}; boa: {daBoa}");

			// ============================================================ L3) os comandos de admin diante da conta ilegivel
			GD.Print("[login] -- L3) os comandos de admin diante da conta de arquivo ilegivel (2026-11-24, o pedido 245) --");
			const string naoAbreComoConta = "existe e nao abre como conta", naoAchei = "nao achei conta nem personagem";
			const string nasceNoLogin = "a conta nasce no primeiro login", nadaMudou = "Nada foi mudado";
			string arquivoDaQuebra = AccountStore.NomeDeArquivo(LgnQuebra) + ".json";
			string pastaInteira = Path.GetFullPath(loja.Pasta);
			// O caminho so fica marcado DEPOIS de a leitura dar certo: marcado e sem os bytes, o fim da bancada apagaria um log que existia.
			string doAdminLog = Path.Combine(loja.Pasta, "admin.log");
			adminLogDeAntes = File.Exists(doAdminLog) ? File.ReadAllBytes(doAdminLog) : null;
			caminhoDoAdminLog = doAdminLog;

			// O QUE O TERMINAL RESPONDEU a uma linha digitada, e o que o painel disse a quem apertou um verbo (pelo funil dos verbos de
			// admin, que roda depois da conferencia de quem e admin).
			List<string> NoTerminal(string linha)
			{
				List<string>? antes = EscutaDoTerminal;
				List<string> ouvido = [];
				EscutaDoTerminal = ouvido;
				try { ExecutarDoTerminal(linha, null!); }   // a arvore so serve ao `parar`, que a bancada nao digita
				finally { EscutaDoTerminal = antes; }
				return ouvido;
			}
			List<string> NoPainel(ServerPlayer? quemAperta, string verbo, string alvo)
			{
				List<string>? antes = EscutaDeAvisos;
				List<string> ouvido = [];
				if (quemAperta == null) return ouvido;
				EscutaDeAvisos = ouvido;
				try { VerboDeAdmin(quemAperta, verbo, alvo); }
				finally { EscutaDeAvisos = antes; }
				return ouvido;
			}
			bool PelaFlag(string conta) => PromoverAContaDaLinhaDeComando(["--server", FlagDoAdmin, conta]);
			// A RESPOSTA INTEIRA: UMA fala so, a do arquivo que existe e nao abre, com a conta como foi digitada e o arquivo dela.
			bool SoDizQueNaoAbre(List<string> falas, string digitada) =>
				falas.Count == 1 && falas[0].Contains(naoAbreComoConta) && falas[0].Contains($"'{digitada}'")
				&& falas[0].Contains($"({AccountStore.NomeDeArquivo(digitada)}.json)");
			bool Intacta(string conta, byte[] noDisco) => File.ReadAllBytes(Caminho(conta)).AsSpan().SequenceEqual(noDisco);
			static string Falas(List<string> falas) => falas.Count == 0 ? "(nada)" : string.Join(" | ", falas.Select(f => $"\"{f}\""));
			// A LINHA DE CONTA ILEGIVEL QUE UM GESTO DEIXOU NO LOG, ou vazio se ele nao deixou nenhuma.
			string LinhaNova(string avisoDeAntes) => ReferenceEquals(UltimoAvisoDeContaIlegivel, avisoDeAntes) ? "" : UltimoAvisoDeContaIlegivel;
			static string OuNenhuma(string linha) => linha.Length > 0 ? linha : "(nenhuma linha de conta ilegivel foi pro log)";

			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			bool noMundo = Responde(a, LgnGravada) && a.Slots != null && EntraNoMundo(a, null);
			ServerPlayer? adm = _players.Values.FirstOrDefault(p => p.Conta == LgnGravada);
			AfirmarLgn("(montagem) a conta da prova esta cortada no disco (ilegivel, ninguem nela) e ha um jogador no mundo pra apertar os verbos do painel",
				noMundo && adm != null && loja.Abrir(LgnQuebra, out _, out _) == AccountStore.Leitura.Ilegivel && CopiasVivas(LgnQuebra) == 0,
				$"no mundo: {noMundo}; o arquivo da prova tem {cortada.Length} bytes (a conta boa tinha {boa.Length})");

			string logAntes = UltimoAvisoDeContaIlegivel;
			List<string> doAdmin = NoTerminal($"admin {LgnQuebraGrafia}");
			string linhaDoTerminal = LinhaNova(logAntes);
			AfirmarLgn("L3a. no TERMINAL, o `admin` na conta de arquivo ilegivel (por outra grafia do nome) responde UMA coisa so -- o arquivo dela existe e nao abre --, sem \"nao achei conta\" e sem \"a conta nasce no primeiro login\"; o arquivo fica byte a byte como estava",
				SoDizQueNaoAbre(doAdmin, LgnQuebraGrafia) && Intacta(LgnQuebra, cortada), Falas(doAdmin));
			AfirmarLgn("L3b. ...e o motivo vai pro LOG do servidor, na linha da conta ilegivel: um comando de admin, o ARQUIVO (nao o nome digitado), o motivo, e que nada foi mudado",
				linhaDoTerminal.Contains("um comando de admin") && linhaDoTerminal.Contains(arquivoDaQuebra) && !linhaDoTerminal.Contains("bancada!login")
				&& MotivoNoAvisoLgn(linhaDoTerminal, nadaMudou).Length > 0 && !linhaDoTerminal.Contains("O login foi recusado"),
				OuNenhuma(linhaDoTerminal));

			string[] outros = ["desadmin", "banir", "perdoar", "calar", "descalar"];
			int certosNoTerminal = 0;
			string erradosNoTerminal = "";
			foreach (string cmd in outros)
			{
				List<string> falas = NoTerminal($"{cmd} {LgnQuebra}");
				if (SoDizQueNaoAbre(falas, LgnQuebra)) certosNoTerminal++;
				else erradosNoTerminal += $" [{cmd}: {Falas(falas)}]";
			}
			List<string> daSenha = NoTerminal($"senha {LgnQuebra} senha-trocada");
			AfirmarLgn("L3c. o mesmo no `desadmin`, `banir`, `perdoar`, `calar`, `descalar` e `senha` do terminal: cada um diz so que o arquivo nao abre -- e que o motivo e o que fazer estao no log do servidor --, e nenhum grava nada (o `senha` nao poe uma conta nova no lugar)",
				certosNoTerminal == outros.Length && SoDizQueNaoAbre(daSenha, LgnQuebra)
				&& daSenha[0].EndsWith(" O motivo e o que fazer estao no log do servidor.") && Intacta(LgnQuebra, cortada),
				$"{certosNoTerminal} de {outros.Length} certos{erradosNoTerminal}; senha: {Falas(daSenha)}");

			string[] verbos = ["admin_promover", "admin_rebaixar", "admin_banir", "admin_perdoar", "admin_classe_rara", "admin_calar"];
			logAntes = UltimoAvisoDeContaIlegivel;
			int certosNoPainel = 0;
			string erradosNoPainel = "";
			foreach (string verbo in verbos)
			{
				List<string> falas = NoPainel(adm, verbo, LgnQuebra);
				if (SoDizQueNaoAbre(falas, LgnQuebra)) certosNoPainel++;
				else erradosNoPainel += $" [{verbo}: {Falas(falas)}]";
			}
			string linhaDoPainel = LinhaNova(logAntes);
			AfirmarLgn("L3d. no PAINEL, promover, rebaixar, banir, perdoar, a classe rara e calar na conta ilegivel dizem a quem apertou so que o arquivo dela existe e nao abre; o log do servidor recebe a linha da conta ilegivel, e o arquivo fica como estava",
				certosNoPainel == verbos.Length && linhaDoPainel.Contains("um comando de admin") && linhaDoPainel.Contains(arquivoDaQuebra)
				&& MotivoNoAvisoLgn(linhaDoPainel, nadaMudou).Length > 0 && Intacta(LgnQuebra, cortada),
				$"{certosNoPainel} de {verbos.Length} certos{erradosNoPainel}; no log: {OuNenhuma(linhaDoPainel)}");

			File.WriteAllBytes(Caminho(LgnQuebra), boa);
			List<string> daTrancada;
			logAntes = UltimoAvisoDeContaIlegivel;
			using (new FileStream(Caminho(LgnQuebra), FileMode.Open, System.IO.FileAccess.Read, FileShare.None))
				daTrancada = NoPainel(adm, "admin_promover", LgnQuebra);
			string motivoDaTrancada = MotivoNoAvisoLgn(LinhaNova(logAntes), nadaMudou);
			AfirmarLgn("L3e. o arquivo que NAO DA PRA LER naquele instante (aberto por outro programa) tem a mesma resposta, e a conta nao e promovida -- o motivo, que traz o caminho da pasta de saves do servidor, vai so pro log: o que o painel mostra nao traz a pasta",
				SoDizQueNaoAbre(daTrancada, LgnQuebra) && motivoDaTrancada.Contains(pastaInteira)
				&& !daTrancada[0].Contains(pastaInteira) && !daTrancada[0].Contains(loja.Pasta) && Intacta(LgnQuebra, boa),
				$"o painel mostrou {Falas(daTrancada)}; o motivo no log: {(motivoDaTrancada.Length > 0 ? motivoDaTrancada : "(nenhum)")}");

			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			logAntes = UltimoAvisoDeContaIlegivel;
			string aindaNaoExisteAntes = UltimoAindaNaoExisteDoAdmin;
			bool promoveuAIlegivel = PelaFlag(LgnQuebra);
			string linhaDaFlag = LinhaNova(logAntes);
			bool semOAindaNaoExiste = ReferenceEquals(UltimoAindaNaoExisteDoAdmin, aindaNaoExisteAntes);
			AfirmarLgn($"L3f. o `{FlagDoAdmin}` com a conta ilegivel nao promove ninguem, deixa o arquivo como esta e escreve no log a linha da conta ilegivel (a flag, o arquivo, o motivo, ninguem promovido, e o aviso de entrar com a conta antes de subir de novo com a flag se a saida for apagar o arquivo) -- e NAO a do \"ainda nao existe: entre uma vez no servidor com ela\"",
				!promoveuAIlegivel && Intacta(LgnQuebra, cortada) && linhaDaFlag.Contains(FlagDoAdmin) && linhaDaFlag.Contains(arquivoDaQuebra)
				&& MotivoNoAvisoLgn(linhaDaFlag, "Ninguem foi promovido").Length > 0 && semOAindaNaoExiste
				&& linhaDaFlag.Contains("entre voce mesmo com a conta ANTES de subir de novo com a flag"),
				$"o \"ainda nao existe\" tambem saiu: {!semOAindaNaoExiste}; {OuNenhuma(linhaDaFlag)}");

			// O NOME RESERVADO: o `mundo.json` existe e nunca foi conta. Se a pasta nao tem um, a bancada poe um mundo vazio (e o tira no fim).
			string caminhoDoMundo = Path.Combine(loja.Pasta, "mundo.json");
			if (!File.Exists(caminhoDoMundo))
			{
				File.WriteAllBytes(caminhoDoMundo, "[]"u8.ToArray());
				mundoDaBancada = caminhoDoMundo;
			}
			byte[] oMundo = File.ReadAllBytes(caminhoDoMundo);
			// (a busca do terminal segue pro nome de PERSONAGEM: se alguma conta da pasta tiver um "Mundo", a bancada nao digita -- o
			// `desadmin` cairia nela -- e a regua reprova na montagem)
			bool ninguemSeChamaMundo = !loja.Todas().Any(ct => string.Equals(ct.Conta, "mundo", StringComparison.OrdinalIgnoreCase)
				|| ct.Slots.Any(sl => sl != null && string.Equals(sl.Nome, "mundo", StringComparison.OrdinalIgnoreCase)));
			logAntes = UltimoAvisoDeContaIlegivel;
			List<string> doMundo = ninguemSeChamaMundo ? NoTerminal("desadmin mundo") : [];
			bool flagNoMundo = PelaFlag("mundo");
			string linhaDoMundo = LinhaNova(logAntes);
			AfirmarLgn("L3g. (guarda) o nome RESERVADO (`mundo`: o arquivo existe e nunca foi conta) nao e chamado de conta ilegivel: o terminal responde \"nao achei\", o `--admin` nao promove, e nenhuma linha manda restaurar ou apagar o arquivo do mundo",
				ninguemSeChamaMundo && AccountStore.NomeReservado("mundo") && loja.Abrir("mundo", out _, out _) == AccountStore.Leitura.Ilegivel
				&& doMundo.Count == 1 && doMundo[0].Contains(naoAchei) && !flagNoMundo && linhaDoMundo.Length == 0
				&& File.ReadAllBytes(caminhoDoMundo).AsSpan().SequenceEqual(oMundo),
				!ninguemSeChamaMundo ? "(montagem) a pasta tem uma conta ou um personagem chamado Mundo: nao digitei"
				: $"o terminal: {Falas(doMundo)}; no log: {(linhaDoMundo.Length > 0 ? linhaDoMundo : "nenhuma linha de conta ilegivel")}");

			logAntes = UltimoAvisoDeContaIlegivel;
			List<string> ninguemNoTerminal = NoTerminal($"admin {LgnNinguem}");
			List<string> ninguemNoPainel = NoPainel(adm, "admin_promover", LgnNinguem);
			aindaNaoExisteAntes = UltimoAindaNaoExisteDoAdmin;
			bool flagEmNinguem = PelaFlag(LgnNinguem);
			bool disseAindaNaoExiste = !ReferenceEquals(UltimoAindaNaoExisteDoAdmin, aindaNaoExisteAntes)
									   && UltimoAindaNaoExisteDoAdmin.Contains("AINDA NAO EXISTE") && UltimoAindaNaoExisteDoAdmin.Contains(LgnNinguem);
			AfirmarLgn("L3h. (guarda) a conta que NAO EXISTE continua com as respostas de sempre -- o terminal diz \"nao achei\" e \"a conta nasce no primeiro login\", o painel \"nao achei\", o `--admin` nao promove e escreve o \"ainda nao existe\" --, sem linha de conta ilegivel no log e sem nascer no disco",
				ninguemNoTerminal.Count == 2 && ninguemNoTerminal[0].Contains(naoAchei) && ninguemNoTerminal[1].Contains(nasceNoLogin)
				&& ninguemNoPainel.Count == 1 && ninguemNoPainel[0].Contains(naoAchei) && !flagEmNinguem && disseAindaNaoExiste
				&& LinhaNova(logAntes).Length == 0 && !File.Exists(Caminho(LgnNinguem)),
				$"o terminal: {Falas(ninguemNoTerminal)}; o painel: {Falas(ninguemNoPainel)}");

			File.WriteAllBytes(Caminho(LgnQuebra), boa);
			logAntes = UltimoAvisoDeContaIlegivel;
			List<string> promoveNoTerminal = NoTerminal($"admin {LgnQuebraGrafia}");
			bool virouNoTerminal = loja.Carregar(LgnQuebra)?.Admin == true;
			List<string> rebaixaNoTerminal = NoTerminal($"desadmin {LgnQuebra}");
			bool voltouNoTerminal = loja.Carregar(LgnQuebra)?.Admin == false;
			List<string> promoveNoPainel = NoPainel(adm, "admin_promover", LgnQuebra);
			bool virouNoPainel = loja.Carregar(LgnQuebra)?.Admin == true;
			NoPainel(adm, "admin_rebaixar", LgnQuebra);
			bool voltouNoPainel = loja.Carregar(LgnQuebra)?.Admin == false;
			bool virouPelaFlag = PelaFlag(LgnQuebra) && loja.Carregar(LgnQuebra)?.Admin == true;
			AfirmarLgn("L3i. (guarda) a conta que ABRE continua sendo promovida e rebaixada pelas tres portas (o terminal, por qualquer grafia; o painel; o `--admin`), sem linha de conta ilegivel no log",
				virouNoTerminal && voltouNoTerminal && virouNoPainel && voltouNoPainel && virouPelaFlag && LinhaNova(logAntes).Length == 0
				&& promoveNoTerminal.Count == 1 && promoveNoTerminal[0].Contains("agora e administradora")
				&& rebaixaNoTerminal.Count == 1 && rebaixaNoTerminal[0].Contains("nao e mais administradora")
				&& promoveNoPainel.Any(f => f.Contains("agora e administradora")),
				$"terminal: {virouNoTerminal}/{voltouNoTerminal}; painel: {virouNoPainel}/{voltouNoPainel}; flag: {virouPelaFlag}");

			// O JOGO DE ANTES, pelas mesmas tres portas: pra quem administra, a conta ilegivel "nao existe".
			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			List<string> antesNoTerminal, antesNoPainel;
			bool antesPelaFlag;
			logAntes = UltimoAvisoDeContaIlegivel;
			aindaNaoExisteAntes = UltimoAindaNaoExisteDoAdmin;
			AccountStore.IlegivelSomeDoAdminDeTeste = true;
			try
			{
				antesNoTerminal = NoTerminal($"admin {LgnQuebra}");
				antesNoPainel = NoPainel(adm, "admin_promover", LgnQuebra);
				antesPelaFlag = PelaFlag(LgnQuebra);
			}
			finally { AccountStore.IlegivelSomeDoAdminDeTeste = false; }
			AfirmarLgn("L3j. CONTRA-EXEMPLO (defeito injetado: pra quem administra a conta ilegivel \"nao existe\", o jogo de antes): o `admin` do terminal responde \"nao achei conta nem personagem\" e manda a pessoa \"entrar uma vez no servidor\" -- o login que o servidor recusa -- a regua REPROVA",
				antesNoTerminal.Count == 2 && antesNoTerminal[0].Contains(naoAchei) && antesNoTerminal[1].Contains(nasceNoLogin) && Intacta(LgnQuebra, cortada),
				Falas(antesNoTerminal));
			bool antesDisseAindaNaoExiste = !ReferenceEquals(UltimoAindaNaoExisteDoAdmin, aindaNaoExisteAntes)
											&& UltimoAindaNaoExisteDoAdmin.Contains("Entre uma vez no servidor com ela");
			AfirmarLgn("L3k. ...o painel responde \"nao achei conta nem personagem\", e o `--admin` escreve no log o \"AINDA NAO EXISTE ... entre uma vez no servidor com ela\", sem linha nenhuma de conta ilegivel",
				antesNoPainel.Count == 1 && antesNoPainel[0].Contains(naoAchei) && !antesPelaFlag && LinhaNova(logAntes).Length == 0
				&& antesDisseAindaNaoExiste,
				$"o painel: {Falas(antesNoPainel)}; linha de conta ilegivel no log: {(LinhaNova(logAntes).Length > 0 ? "SIM" : "nenhuma")}; o \"ainda nao existe\" saiu: {antesDisseAindaNaoExiste}");

			// O JOGADOR DENTRO E O ARQUIVO DELE ESTRAGADO NO DISCO: o `calar` do painel no alvo marcado.
			File.WriteAllBytes(Caminho(LgnQuebra), boa);
			bool qNoMundo = Responde(q, LgnQuebra) && q.Slots != null && EntraNoMundo(q, null);
			ServerPlayer? quebrado = _players.Values.FirstOrDefault(p => p.Conta == LgnQuebra);
			// (a guarda da L3q, com o arquivo ainda BOM: o `calar` no alvo marcado cala -- no jogo e no disco -- e, apertado de novo, descala)
			List<string> doCalarBom = NoPainel(adm, "admin_calar", quebrado?.Name ?? "");
			bool calouOBom = quebrado != null && EstaCalado(quebrado) && loja.Carregar(LgnQuebra)?.Calada == true;
			List<string> doDescalarBom = NoPainel(adm, "admin_calar", quebrado?.Name ?? "");
			bool descalouOBom = quebrado != null && !EstaCalado(quebrado) && loja.Carregar(LgnQuebra)?.Calada == false;
			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			List<string> antesDoCalar;
			AccountStore.IlegivelSomeDoAdminDeTeste = true;
			try { antesDoCalar = NoPainel(adm, "admin_calar", quebrado?.Name ?? ""); }
			finally { AccountStore.IlegivelSomeDoAdminDeTeste = false; }
			bool caladoComDefeito = quebrado != null && EstaCalado(quebrado);
			logAntes = UltimoAvisoDeContaIlegivel;
			List<string> doCalar = NoPainel(adm, "admin_calar", quebrado?.Name ?? "");
			string linhaDoCalar = LinhaNova(logAntes);
			AfirmarLgn("L3l. o `calar` do painel num jogador que esta NO MUNDO e cujo arquivo estragou no disco diz que o arquivo da conta dele existe e nao abre, nao cala ninguem e deixa o arquivo como esta -- e a linha do log diz ao dono que ele esta no jogo (a saida dele regrava o arquivo)",
				qNoMundo && quebrado != null && SoDizQueNaoAbre(doCalar, LgnQuebra) && !EstaCalado(quebrado) && Intacta(LgnQuebra, cortada)
				&& linhaDoCalar.Contains(arquivoDaQuebra) && linhaDoCalar.Contains("O dono da conta esta no jogo"),
				$"no mundo: {qNoMundo}; o painel mostrou {Falas(doCalar)}; no log: {OuNenhuma(linhaDoCalar)}");
			AfirmarLgn("L3m. CONTRA-EXEMPLO (o mesmo defeito): o painel responde \"nao achei a conta desse jogador\" -- de quem esta na tela -- a regua REPROVA",
				qNoMundo && antesDoCalar.Count == 1 && antesDoCalar[0].Contains("nao achei a conta desse jogador") && !caladoComDefeito,
				Falas(antesDoCalar));
			bool qSaiu = Sai(q);
			AccountStore.Leitura daCurada = loja.Abrir(LgnQuebra, out AccountSave? curada, out _);
			AfirmarLgn("L3n. (guarda) ...e a saida desse jogador regrava o arquivo inteiro a partir da copia viva: a conta volta a abrir, com o personagem",
				qSaiu && daCurada == AccountStore.Leitura.Lida && curada?.Slots[0]?.Nome == "Quebrado",
				$"saiu: {qSaiu}; o arquivo depois da saida: {daCurada}, {new FileInfo(Caminho(LgnQuebra)).Length} bytes");

			// O HOMONIMO: a conta vizinha ganha um personagem com o NOME da conta da prova (posto a mao no arquivo -- so a busca por
			// personagem o le). Com a conta da prova ilegivel, o nome digitado e o dela e o do personagem da vizinha.
			AccountSave? vizinha = loja.Carregar(LgnVizinha);
			CharacterSave? homonimo = loja.Carregar(LgnGravada)?.Slots[0];
			bool haHomonimo = vizinha != null && homonimo != null;
			if (vizinha != null && homonimo != null)
			{
				homonimo.Nome = LgnQuebra;
				vizinha.Slots[0] = homonimo;
				loja.Gravar(vizinha);
			}
			byte[] daVizinha = File.Exists(Caminho(LgnVizinha)) ? File.ReadAllBytes(Caminho(LgnVizinha)) : [];
			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			List<string> antesDoBanir;
			AccountStore.IlegivelSomeDoAdminDeTeste = true;
			try { antesDoBanir = NoTerminal($"banir {LgnQuebra}"); }
			finally { AccountStore.IlegivelSomeDoAdminDeTeste = false; }
			bool vizinhaBanida = loja.Carregar(LgnVizinha)?.Banida == true;
			if (daVizinha.Length > 0) File.WriteAllBytes(Caminho(LgnVizinha), daVizinha);
			List<string> doBanir = NoTerminal($"banir {LgnQuebra}");
			AfirmarLgn("L3o. o nome de CONTA vence mesmo com o arquivo ilegivel: havendo OUTRA conta com um personagem desse nome, o `banir` do terminal diz que o arquivo nao abre e NAO cai na outra conta",
				haHomonimo && SoDizQueNaoAbre(doBanir, LgnQuebra) && Intacta(LgnVizinha, daVizinha) && Intacta(LgnQuebra, cortada),
				Falas(doBanir));
			AfirmarLgn("L3p. CONTRA-EXEMPLO (o mesmo defeito): o `banir` com o nome da conta ilegivel BANE A OUTRA CONTA, a dona do personagem de mesmo nome -- a regua REPROVA",
				haHomonimo && vizinhaBanida && antesDoBanir.Any(f => f.Contains($"conta '{LgnVizinha}' banida")),
				$"o terminal: {Falas(antesDoBanir)}; a conta vizinha ficou banida no disco: {vizinhaBanida}");
			AfirmarLgn("L3q. (guarda) o `calar` do painel num jogador NO MUNDO com o arquivo BOM continua calando (no jogo e no disco) e, apertado de novo, descalando",
				// (2026-11-26, o pedido 258) a resposta do PAINEL, inteira: o calado passou a ler "voce foi calado." (era "um administrador te
				// calou."), e o trecho "foi calado" sozinho casaria com a frase dele -- a regua deixaria de pedir a resposta a quem calou
				qNoMundo && calouOBom && descalouOBom && doCalarBom.Any(f => f == $"{quebrado?.Name} foi calado.")
				&& doDescalarBom.Any(f => f.Contains("pode falar de novo")),
				$"calou: {calouOBom} ({Falas(doCalarBom)}); descalou: {descalouOBom} ({Falas(doDescalarBom)})");

			// ============================================================ L4) as listas de contas diante do arquivo que nao abre
			GD.Print("[login] -- L4) o `contas` e o `admins` do terminal e a lista do painel diante do arquivo de conta que nao abre (2026-11-24, o pedido 246) --");
			const string quemListaNoPainel = "o painel de admin listou as contas", saiMarcada = "A conta sai MARCADA nas listas";
			const string comeco = "  [ILEGIVEL]  -- existe e nao abre como conta: ", comecoOnline = "  [ILEGIVEL]  [online]  -- existe e nao abre como conta: ";
			const string naoDaPraSaber = "nao da pra saber se e administradora a conta de arquivo ILEGIVEL: ";
			// TRES ARQUIVOS DE CONTA QUE NAO ABREM -- um de nome comprido (54 letras: maior que o teto de 48 do pacote), um `null`, que a
			// varredura pulava CALADA, e a conta cortada da prova -- nessa ordem de nome. E TRES QUE NAO SAO CONTA ILEGIVEL: dois que ABREM
			// sem nome de conta (o `{}` e o `"Conta": null` que a L1 deixou na pasta) e o SOLTO, de nome que conta nenhuma abre (maiusculas,
			// espacos: a copia que alguem deixou na pasta). Esses so ficavam de fora; desde o pedido 249 o `contas` os mostra a parte, depois
			// dos que nao abrem (a L6) -- o `admins`, o pacote do painel e o log continuam sem eles.
			string daComprida = AccountStore.NomeDeArquivo(LgnComprida), doNull = AccountStore.NomeDeArquivo(LgnNull);
			string daQuebra = AccountStore.NomeDeArquivo(LgnQuebra), daBrotou = AccountStore.NomeDeArquivo(LgnBrotou);
			string arquivoDaOca = AccountStore.NomeDeArquivo(LgnOca) + ".json", arquivoDaNula = AccountStore.NomeDeArquivo(LgnNula) + ".json";
			const string solto = "Bancada Login COPIA de seguranca (2)", deCaixa = "Bancada_Login_Caixa";
			string[] marcados = [daComprida + ".json", doNull + ".json", arquivoDaQuebra];
			// (pedido 249) os arquivos a parte desta montagem, em ordem de nome (a maiuscula vem antes), e as linhas como o `contas` as escreve
			string[] aParteDaMontagem = [solto + ".json", arquivoDaNula, arquivoDaOca];
			const string semNomeDeConta = "  [SEM NOME]  -- abre, e nao traz nome de conta dentro";
			const string comecoDoSolto = "  [SOLTO]  -- conta nenhuma abre um arquivo com este nome; ";
			byte[] nulaNoDisco = File.Exists(Caminho(LgnNula)) ? File.ReadAllBytes(Caminho(LgnNula)) : [];
			(string, bool)[] ninguemNoMundo = [(daComprida[..45] + "...", false), (doNull, false), (daQuebra, false)];
			string caminhoDoSolto = Path.Combine(loja.Pasta, solto + ".json"), caminhoDaCaixa = Path.Combine(loja.Pasta, deCaixa + ".json");
			soltosDaBancada.Add(caminhoDoSolto);
			soltosDaBancada.Add(caminhoDaCaixa);
			// (a L2 deixa na pasta um arquivo que nao abre, o lixo que brotou com o login em curso, e a L3 deixa a conta da prova cortada: o
			// lixo sai e a conta volta a abrir, pra pasta comecar SEM arquivo de conta ilegivel -- os tres sao os que esta familia poe)
			if (File.Exists(Caminho(LgnLixo))) File.Delete(Caminho(LgnLixo));
			// (...e o de maiuscula que uma corrida cortada no meio pode ter deixado: no Windows ele e arquivo de conta, e travaria a montagem)
			if (File.Exists(caminhoDaCaixa)) File.Delete(caminhoDaCaixa);
			File.WriteAllBytes(Caminho(LgnQuebra), boa);
			loja.Todas(out List<AccountStore.ArquivoIlegivel> sobras);
			File.WriteAllBytes(Caminho(LgnComprida), cortada);
			File.WriteAllBytes(Caminho(LgnNull), "null"u8.ToArray());
			File.WriteAllBytes(Caminho(LgnOca), "{}"u8.ToArray());
			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			File.WriteAllBytes(caminhoDoSolto, cortada);

			// O QUE UM GESTO DEIXOU NO LOG: as linhas de conta ilegivel, na ordem em que sairam.
			List<string> NoLog(Action gesto)
			{
				List<string>? antes = EscutaDaContaIlegivel;
				List<string> linhas = [];
				EscutaDaContaIlegivel = linhas;
				try { gesto(); }
				finally { EscutaDaContaIlegivel = antes; }
				return linhas;
			}
			// AS LISTAS COMO ERAM (o defeito ligado: o jogo de antes). De quebra elas ESQUECEM o que ja anotaram no log -- a varredura sem
			// ilegivel nenhum esvazia a conta delas --, e a medida seguinte parte do zero.
			T ComoAntes<T>(Func<T> lista)
			{
				AccountStore.IlegivelSomeDasListasDeTeste = true;
				try { return lista(); }
				finally { AccountStore.IlegivelSomeDasListasDeTeste = false; }
			}
			// O `contas` COMO ERA ANTES DO PEDIDO 249 (o defeito ligado): o solto e os que abrem sem nome de conta so de fora.
			T SemOsAParte<T>(Func<T> lista)
			{
				AccountStore.SoltoESemNomeForaDoContasDeTeste = true;
				try { return lista(); }
				finally { AccountStore.SoltoESemNomeForaDoContasDeTeste = false; }
			}
			PacoteLgn OPacote() => PacoteLgn.Ler(PacoteDeContas().CopyData());
			static string Depois(List<(string Arquivo, bool NoMundo)> depois) =>
				depois.Count == 0 ? "(nada)" : string.Join(", ", depois.Select(d => $"'{d.Arquivo}' ({(d.NoMundo ? "no mundo" : "fora")})"));
			// SO O QUE INTERESSA DA LISTA, pro detalhe: o cabecalho, as linhas marcadas e a do fim.
			static string Marcadas(List<string> lista) =>
				Falas([.. lista.Where(l => l.StartsWith("-- ") || l.Contains("[ILEGIVEL]") || l.Contains("CONTA ILEGIVEL") || l.StartsWith("nenhuma")
										   || l.Contains("[SOLTO]") || l.Contains("[SEM NOME]"))]);

			int n = loja.Todas().Count;   // as contas que abrem
			int lidas0 = AccountStore.ContasLidasEmVarredura;
			List<string> contasAntes = ComoAntes(() => NoTerminal("contas"));
			int lidasAntes = AccountStore.ContasLidasEmVarredura - lidas0;
			List<string> adminsAntes = ComoAntes(() => NoTerminal("admins"));
			PacoteLgn pacoteAntes = ComoAntes(OPacote);
			AfirmarLgn("(montagem) a pasta nao tinha arquivo de conta ilegivel nenhum, e agora tem contas que abrem, tres arquivos de conta que nao abrem, dois que abrem sem nome de conta (o `{}` e o de conta nula, que a L1 deixou) e um solto, de nome que conta nenhuma abre; ninguem esta na conta cortada",
				sobras.Count == 0 && n >= 2 && marcados.All(m => File.Exists(Path.Combine(loja.Pasta, m))) && File.Exists(caminhoDoSolto)
				&& loja.Abrir(LgnOca, out AccountSave? aOca, out _) == AccountStore.Leitura.Lida && aOca is { Conta: "" }
				&& nulaNoDisco.Length > 0 && loja.Abrir(LgnNula, out AccountSave? aNula, out _) == AccountStore.Leitura.Lida && aNula is { Conta: null }
				&& loja.Abrir(LgnNull, out _, out _) == AccountStore.Leitura.Ilegivel
				&& loja.Abrir(LgnComprida, out _, out _) == AccountStore.Leitura.Ilegivel
				&& loja.Abrir(LgnQuebra, out _, out _) == AccountStore.Leitura.Ilegivel && CopiasVivas(LgnQuebra) == 0,
				sobras.Count > 0 ? $"a pasta ja tinha arquivo ilegivel: {string.Join(", ", sobras.Select(i => i.Nome + ".json"))}"
								 : $"{n} conta(s) que abrem; {loja.Quantas()} arquivo(s) de conta na pasta");

			lidas0 = AccountStore.ContasLidasEmVarredura;
			int reabertos0 = AccountStore.ArquivosReabertosEmVarredura;
			List<string> contasAgora = [];
			List<string> noLogDoContas = NoLog(() => contasAgora = NoTerminal("contas"));
			int lidasAgora = AccountStore.ContasLidasEmVarredura - lidas0, reabertos = AccountStore.ArquivosReabertosEmVarredura - reabertos0;
			int arquivosNaPasta = loja.Quantas();
			// (pedido 249) a MESMA lista, no mesmo instante, como era antes: sem os arquivos a parte (a L6 compara as duas)
			List<string> contasSemOsAParte = SemOsAParte(() => NoTerminal("contas"));
			List<string> asMarcadas = [.. contasAgora.Skip(1 + n).Take(marcados.Length)];
			bool marcadasCertas = asMarcadas.Count == marcados.Length
				&& Enumerable.Range(0, marcados.Length).All(k => asMarcadas[k].StartsWith($"  {marcados[k]}{comeco}")
															 && asMarcadas[k].Length > $"  {marcados[k]}{comeco}".Length);
			// (o motivo do arquivo CORTADO, como o `contas` o diz na linha da conta da prova: o solto tem os mesmos bytes, e o mesmo motivo)
			string motivoDoCorte = marcadasCertas ? asMarcadas[2][$"  {marcados[2]}{comeco}".Length..] : "";
			AfirmarLgn("L4a. no TERMINAL, o `contas` mostra os arquivos de conta que nao abrem, MARCADOS e no fim da lista -- o de nome comprido, o `null` e a conta cortada, em ordem de nome --, cada um com o nome do arquivo e o motivo; o cabecalho conta os grupos do fim (eles e os tres arquivos a parte do pedido 249, que vem logo depois) e a ultima linha diz onde esta o que fazer",
				contasAgora.Count == contasAntes.Count + marcados.Length + aParteDaMontagem.Length + 1
				&& contasAgora[0] == $"-- {n} conta(s), e {marcados.Length} arquivo(s) de conta que NAO ABRE(M) e {aParteDaMontagem.Length} arquivo(s) SOLTO(S), SEM NOME ou de OUTRO NOME (no fim da lista) --"
				&& marcadasCertas && contasAgora[^1] == "o que fazer com arquivo de conta ilegivel esta no log do servidor (as linhas CONTA ILEGIVEL).",
				Marcadas(contasAgora));
			AfirmarLgn("L4b. ...e as contas que abrem saem como antes, linha a linha; o arquivo do mundo continua fora da lista, e o que ABRE sem nome de conta (`{}`) nao sai entre as contas nem entre os arquivos que nao abrem",
				contasAgora.Skip(1).Take(n).SequenceEqual(contasAntes.Skip(1)) && File.Exists(Caminho(LgnOca))
				&& !contasAgora.Any(l => l.Contains("mundo.json")) && !contasAgora.Take(1 + n + marcados.Length).Any(l => l.Contains(arquivoDaOca)),
				$"{n} linha(s) de conta");
			AfirmarLgn("L4c. CONTRA-EXEMPLO (defeito injetado: as listas so deixam de fora o arquivo que nao abre, o jogo de antes): o `contas` e o cabecalho de sempre e uma linha por conta que abre, sem linha nenhuma dos tres arquivos nem marca de ilegivel -- as contas somem da lista -- a regua REPROVA",
				contasAntes.Count == n + 1 && contasAntes[0] == $"-- {n} conta(s) --"
				&& !contasAntes.Any(l => l.Contains("[ILEGIVEL]") || marcados.Any(m => l.Contains(m))),
				$"\"{contasAntes[0]}\" e {contasAntes.Count - 1} linha(s) de conta");

			List<string> adminsAgora = [];
			int reabertosDoAdmins0 = AccountStore.ArquivosReabertosEmVarredura;
			List<string> noLogDoAdmins = NoLog(() => adminsAgora = NoTerminal("admins"));
			int reabertosDoAdmins = AccountStore.ArquivosReabertosEmVarredura - reabertosDoAdmins0;
			string linhaDosArquivos = $"{naoDaPraSaber}{string.Join(", ", marcados)} -- o motivo esta em `contas`.";
			AfirmarLgn("L4d. o `admins` do terminal diz, numa linha a mais, que nao da pra saber se e administradora a conta de arquivo ilegivel, e quais sao os arquivos -- e, sem conta que abre marcada, a primeira linha deixa de jurar \"nenhuma ainda\": diz que nenhuma conta QUE ABRE e administradora",
				adminsAntes.Count == 1 && adminsAntes[0].StartsWith("nenhuma conta e administradora ainda")
				&& adminsAgora.Count == 2 && adminsAgora[0] == "nenhuma conta que abre e administradora." && adminsAgora[1] == linhaDosArquivos,
				Falas(adminsAgora));

			PacoteLgn pacote = default;
			int reabertosDoPacote0 = AccountStore.ArquivosReabertosEmVarredura;
			List<string> noLogDoPacote = NoLog(() => pacote = OPacote());
			int reabertosDoPacote = AccountStore.ArquivosReabertosEmVarredura - reabertosDoPacote0;
			List<(string Arquivo, bool NoMundo)> depois = DepoisDaListaLgn(pacote.Bytes, pacote.Fim, out int sobrou);
			AfirmarLgn("L4e. o PACOTE da lista do painel comeca com os bytes do pacote de antes -- o cliente de antes le as mesmas contas e para onde parava -- e DEPOIS deles vem os tres arquivos que nao abrem: o nome sem o `.json` (o comprido, cortado no teto de 48 letras do leitor) e ninguem no mundo; nao sobra byte",
				pacoteAntes.Fim == pacoteAntes.Bytes.Length && pacote.Bytes.Length > pacoteAntes.Bytes.Length
				&& pacote.Bytes.AsSpan(0, pacoteAntes.Bytes.Length).SequenceEqual(pacoteAntes.Bytes) && pacote.Fim == pacoteAntes.Bytes.Length
				&& pacote.Nomes.SequenceEqual(pacoteAntes.Nomes) && sobrou == 0 && depois.SequenceEqual(ninguemNoMundo),
				$"de antes: {pacoteAntes.Bytes.Length} bytes, {pacoteAntes.Nomes.Count} conta(s); agora: {pacote.Bytes.Length} bytes, a lista acaba no {pacote.Fim}; depois dela: {Depois(depois)}; sobraram {sobrou}");
			AfirmarLgn("L4f. CONTRA-EXEMPLO (o mesmo defeito): o `admins` e uma linha so, sem aviso nenhum, e o pacote do painel acaba onde a lista de contas acaba, sem a conta cortada entre as contas -- a regua REPROVA",
				adminsAntes.Count == 1 && !adminsAntes[0].Contains("ILEGIVEL") && pacoteAntes.Fim == pacoteAntes.Bytes.Length
				&& !pacoteAntes.Nomes.Any(nome => string.Equals(nome, LgnQuebra, StringComparison.OrdinalIgnoreCase)),
				$"o `admins`: {Falas(adminsAntes)}; o pacote: {pacoteAntes.Bytes.Length} bytes, a lista acaba no {pacoteAntes.Fim}");

			List<string> noLogDoRepetido = NoLog(() => NoTerminal("contas"));
			bool cadaUmComASua = noLogDoContas.Count == marcados.Length
				&& Enumerable.Range(0, marcados.Length).All(k =>
					noLogDoContas[k].StartsWith($"[server] CONTA ILEGIVEL: o terminal listou as contas e o arquivo {marcados[k]} nao abre como conta (")
					&& MotivoNoAvisoLgn(noLogDoContas[k], saiMarcada + ": o login dela e recusado").Length > 0);
			AfirmarLgn("L4g. a primeira lista deixa no LOG uma linha de conta ilegivel por arquivo -- quem listou, o arquivo, o motivo, que a conta sai marcada e que o login dela e recusado --, e as listas seguintes (o `admins`, a do painel, o `contas` de novo) nao escrevem mais nada enquanto o arquivo continuar ilegivel pelo mesmo motivo",
				cadaUmComASua && noLogDoAdmins.Count == 0 && noLogDoPacote.Count == 0 && noLogDoRepetido.Count == 0,
				$"a primeira: {noLogDoContas.Count} linha(s); o `admins`: {noLogDoAdmins.Count}; o painel: {noLogDoPacote.Count}; o `contas` de novo: {noLogDoRepetido.Count}"
				+ (noLogDoContas.Count > 0 ? $"; a ultima: {noLogDoContas[^1]}" : ""));
			AfirmarLgn("L4h. a lista le a pasta UMA vez: desserializa as mesmas contas que a de antes, e so abre de novo os arquivos que ficaram de fora dela -- o `admins` e a do painel, so os de conta (o solto, que conta nenhuma abre, nem isso); o `contas`, que desde o pedido 249 mostra o solto, tambem ele",
				lidasAgora == lidasAntes && reabertos == arquivosNaPasta - n && reabertosDoAdmins == arquivosNaPasta - n - 1
				&& reabertosDoPacote == reabertosDoAdmins && reabertosDoAdmins >= marcados.Length + 2,
				$"contas lidas: {lidasAgora} (antes {lidasAntes}); arquivos abertos de novo: {reabertos} no `contas`, {reabertosDoAdmins} no `admins`, {reabertosDoPacote} no painel ({arquivosNaPasta} arquivo(s) na pasta, {n} na lista, 1 solto)");

			ComoAntes(() => NoTerminal("contas"));
			List<string> noLogDoPainelPrimeiro = NoLog(() => OPacote());
			List<string> noLogDoTerminalDepois = NoLog(() => NoTerminal("contas"));
			AfirmarLgn("L4i. ...e quem assina a linha e a PRIMEIRA lista que mostra o arquivo: pedida primeiro a do painel, as tres linhas dizem que foi o painel de admin, e o `contas` do terminal em seguida nao escreve nenhuma",
				noLogDoPainelPrimeiro.Count == marcados.Length && noLogDoPainelPrimeiro.All(l => l.Contains(quemListaNoPainel)) && noLogDoTerminalDepois.Count == 0,
				$"o painel: {noLogDoPainelPrimeiro.Count} linha(s); o terminal depois: {noLogDoTerminalDepois.Count}");
			AfirmarLgn("L4j. nenhuma lista grava nada: os tres arquivos que nao abrem, os dois que abrem sem nome e o solto ficam byte a byte como estavam",
				Intacta(LgnQuebra, cortada) && Intacta(LgnComprida, cortada) && File.ReadAllBytes(caminhoDoSolto).AsSpan().SequenceEqual(cortada)
				&& File.ReadAllBytes(Caminho(LgnNull)).AsSpan().SequenceEqual("null"u8) && File.ReadAllBytes(Caminho(LgnOca)).AsSpan().SequenceEqual("{}"u8)
				&& Intacta(LgnNula, nulaNoDisco),
				$"a conta cortada: {new FileInfo(Caminho(LgnQuebra)).Length} bytes");

			// O ARQUIVO QUE NAO DA PRA LER NAQUELE INSTANTE: o motivo dele traz o caminho inteiro (a pasta de saves da maquina).
			bool haBrotou = loja.Abrir(LgnBrotou, out _, out _) == AccountStore.Leitura.Lida;
			List<string> contasComTrancada = [];
			PacoteLgn pacoteComTrancada = default;
			if (haBrotou)
				using (new FileStream(Caminho(LgnBrotou), FileMode.Open, System.IO.FileAccess.Read, FileShare.None))
				{
					contasComTrancada = NoTerminal("contas");
					pacoteComTrancada = OPacote();
				}
			string linhaDaTrancada = contasComTrancada.FirstOrDefault(l => l.StartsWith($"  {daBrotou}.json{comeco}")) ?? "";
			List<string> motivos = [.. contasComTrancada.Where(l => l.Contains(comeco)).Select(l => l[(l.IndexOf(comeco, StringComparison.Ordinal) + comeco.Length)..])];
			string textoDoPacote = haBrotou ? Encoding.UTF8.GetString(pacoteComTrancada.Bytes) : "";
			AfirmarLgn("L4k. O MOTIVO NAO VIAJA: com um arquivo que nao da pra ler naquele instante (aberto por outro programa), o terminal mostra o motivo inteiro -- que traz a pasta de saves da maquina --, e o pacote do painel traz o arquivo sem motivo nenhum e sem a pasta",
				haBrotou && linhaDaTrancada.Contains(pastaInteira) && motivos.Count == marcados.Length + 1 && motivos.All(m => m.Length > 0)
				&& DepoisDaListaLgn(pacoteComTrancada.Bytes, pacoteComTrancada.Fim, out _).Any(d => d.Arquivo == daBrotou)
				&& !textoDoPacote.Contains(pastaInteira) && !textoDoPacote.Contains(loja.Pasta) && !textoDoPacote.Contains("abre como conta")
				&& !motivos.Any(m => textoDoPacote.Contains(m)),
				haBrotou ? $"no terminal: \"{linhaDaTrancada}\"; depois da lista, no pacote: {Depois(DepoisDaListaLgn(pacoteComTrancada.Bytes, pacoteComTrancada.Fim, out _))}"
						 : "(montagem) a conta que a bancada tranca nao abre");

			// CONSERTADO E ESTRAGADO DE NOVO, e depois com OUTRO motivo.
			File.WriteAllBytes(Caminho(LgnQuebra), boa);
			List<string> contasComABoa = [];
			List<string> noLogComABoa = NoLog(() => contasComABoa = NoTerminal("contas"));
			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			List<string> noLogDeNovo = NoLog(() => NoTerminal("contas"));
			File.WriteAllBytes(Caminho(LgnQuebra), "isto nao e uma conta"u8.ToArray());
			List<string> noLogOutroMotivo = NoLog(() => NoTerminal("contas"));
			List<string> noLogOutroMotivoDeNovo = NoLog(() => NoTerminal("admins"));
			AfirmarLgn("L4l. CONSERTADO o arquivo, a conta volta pra lista sem marca e sem linha no log; ESTRAGADO DE NOVO, a linha volta (uma, a dele); e com OUTRO motivo sai outra linha, uma vez",
				contasComABoa.Any(l => l.StartsWith($"  {LgnQuebra}  ")) && !contasComABoa.Any(l => l.Contains(arquivoDaQuebra)) && noLogComABoa.Count == 0
				&& noLogDeNovo.Count == 1 && noLogDeNovo[0].Contains($"o arquivo {arquivoDaQuebra} nao abre")
				&& noLogOutroMotivo.Count == 1 && noLogOutroMotivo[0].Contains($"o arquivo {arquivoDaQuebra} nao abre")
				&& MotivoNoAvisoLgn(noLogOutroMotivo[0], saiMarcada).Length > 0
				&& MotivoNoAvisoLgn(noLogOutroMotivo[0], saiMarcada) != MotivoNoAvisoLgn(noLogDeNovo[0], saiMarcada) && noLogOutroMotivoDeNovo.Count == 0,
				$"consertado: {noLogComABoa.Count} linha(s); estragado de novo: {noLogDeNovo.Count}; outro motivo: {noLogOutroMotivo.Count} e, na lista seguinte, {noLogOutroMotivoDeNovo.Count}");

			// O DONO NA CONTA: primeiro so na tela de selecao, depois com o corpo no mundo (ele entra com o arquivo bom; estraga depois).
			File.WriteAllBytes(Caminho(LgnQuebra), boa);
			bool qNaSelecao = Responde(q, LgnQuebra) && q.Slots != null;
			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			ComoAntes(() => NoTerminal("contas"));
			List<string> contasNaSelecao = [], contasNoMundo = [];
			PacoteLgn pacoteNaSelecao = default, pacoteNoMundo = default;
			List<string> noLogNaSelecao = NoLog(() => { contasNaSelecao = NoTerminal("contas"); pacoteNaSelecao = OPacote(); });
			File.WriteAllBytes(Caminho(LgnQuebra), boa);
			bool qNoMundoDeNovo = qNaSelecao && EntraNoMundo(q, null);
			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			ComoAntes(() => NoTerminal("contas"));
			List<string> noLogNoMundo = NoLog(() => { contasNoMundo = NoTerminal("contas"); pacoteNoMundo = OPacote(); });
			List<(string Arquivo, bool NoMundo)> depoisNaSelecao = DepoisDaListaLgn(pacoteNaSelecao.Bytes, pacoteNaSelecao.Fim, out _);
			List<(string Arquivo, bool NoMundo)> depoisNoMundo = DepoisDaListaLgn(pacoteNoMundo.Bytes, pacoteNoMundo.Fim, out _);
			string DaQuebra(List<string> linhas) => linhas.FirstOrDefault(l => l.Contains(arquivoDaQuebra)) ?? "";
			AfirmarLgn("L4m. com o dono da conta na TELA DE SELECAO, o terminal marca o arquivo dela com [online] -- ele conta a selecao, como nas outras linhas --, e so o dela",
				qNaSelecao && DaQuebra(contasNaSelecao).StartsWith($"  {arquivoDaQuebra}{comecoOnline}")
				&& contasNaSelecao.Count(l => l.Contains("[ILEGIVEL]  [online]")) == 1,
				$"na selecao: {qNaSelecao}; no terminal: \"{DaQuebra(contasNaSelecao)}\"");
			AfirmarLgn("L4n. ...o pacote do painel diz que NINGUEM esta no mundo com ela (o online do painel e o corpo no mundo, como o das contas)",
				qNaSelecao && depoisNaSelecao.SequenceEqual(ninguemNoMundo),
				$"no pacote: {Depois(depoisNaSelecao)}");
			AfirmarLgn("L4o. ...e a linha do log e a comum: a conta sai marcada, o login dela e recusado",
				qNaSelecao && DaQuebra(noLogNaSelecao).Contains(saiMarcada + ": o login dela e recusado"),
				OuNenhuma(DaQuebra(noLogNaSelecao)));
			AfirmarLgn("L4p. com o dono NO MUNDO e o arquivo dele estragado no disco, o terminal e o pacote do painel marcam o arquivo como online -- e so o dele",
				qNoMundoDeNovo && DaQuebra(contasNoMundo).StartsWith($"  {arquivoDaQuebra}{comecoOnline}")
				&& depoisNoMundo.SequenceEqual([ninguemNoMundo[0], ninguemNoMundo[1], (daQuebra, true)]),
				$"no mundo: {qNoMundoDeNovo}; no terminal: \"{DaQuebra(contasNoMundo)}\"; no pacote: {Depois(depoisNoMundo)}");
			AfirmarLgn("L4q. ...e a linha do log diz ao dono do servidor que ele esta no jogo (a saida dele regrava o arquivo), e nao que o login e recusado",
				qNoMundoDeNovo && DaQuebra(noLogNoMundo).Contains(saiMarcada + ". O dono dela esta no jogo")
				&& !DaQuebra(noLogNoMundo).Contains("o login dela e recusado"),
				OuNenhuma(DaQuebra(noLogNoMundo)));
			bool qSaiuDeNovo = Sai(q);

			IlegivelNaLista comControle = NaLista(new AccountStore.ArquivoIlegivel("bancada_login_controle", "motivo\r\nquebrado\u0007"));
			AfirmarLgn("L4r. (guarda) o MOTIVO perde o caractere de CONTROLE antes de ir pra lista e pro log (ele pode repetir o que esta escrito dentro do arquivo: uma quebra de linha ali nao escreve uma linha a mais no terminal)",
				comControle.Arquivo == "bancada_login_controle" && comControle.Porque == "motivo??quebrado?" && !comControle.NoMundo && !comControle.EmUso,
				$"'{comControle.Porque}'");
			// (o corpo sem conta da L1m, posto a mao de novo: fica fora de toda zona, e o fim da bancada o tira)
			semConta = new ServerPlayer
			{
				Id = _nextId++, Peer = null, Name = "Sem Conta da Bancada", Race = "Human", Genero = "Male", Idade = 25,
				Zone = ZoneKey.Interior("BancadaDoLogin", 1), Conta = "", Slot = -1,
				Ficha = new Fighter { Race = "Human", BP = 100 }, Livro = new Jandirus.Core.Skills.SkillBook(),
			};
			_players[semConta.Id] = semConta;
			bool haCorpoSemConta = _players.Values.Any(p => p.Conta == "");
			AfirmarLgn("L4s. (guarda) o corpo SEM CONTA (todo NPC) nao poe ninguem no arquivo `sem_nome`, o do nome vazio: um `sem_nome.json` ilegivel nao sairia como online",
				haCorpoSemConta && AccountStore.NomeDeArquivo("") == "sem_nome"
				&& !ArquivoDeContaEmUso("sem_nome", soNoMundo: true) && !ArquivoDeContaEmUso("sem_nome", soNoMundo: false),
				$"ha corpo sem conta no mundo: {haCorpoSemConta}");
			_players.Remove(semConta.Id);
			semConta = null;

			// A PASTA DE TRAS PRA FRENTE (no Windows ela ja vem em ordem de nome: sem virar, a ordem da lista nao provaria nada).
			List<AccountStore.ArquivoIlegivel> aoContrario;
			AccountStore.PastaAoContrarioDeTeste = true;
			try { loja.Todas(out aoContrario); }
			finally { AccountStore.PastaAoContrarioDeTeste = false; }
			// (a saida do dono regravou a conta cortada: nesta hora os arquivos de conta que nao abrem sao dois, o comprido e o `null`)
			AfirmarLgn("L4t. (guarda) os arquivos saem em ordem de nome venham como vierem da pasta (no Linux do servidor dedicado ela nao promete ordem): com a varredura de tras pra frente, a lista e a mesma",
				aoContrario.Select(i => i.Nome).SequenceEqual([daComprida, doNull]),
				string.Join(", ", aoContrario.Select(i => i.Nome)));

			// O ARQUIVO SOLTO E O DE NOME COM MAIUSCULA. O solto (espacos, parenteses) conta nenhuma abre, em disco nenhum. O de maiuscula
			// depende do disco: no Windows ele E o arquivo da conta de mesmo nome em minusculas (o login o enxerga, e a lista o marca); no
			// Linux nao e de ninguem. A regua pergunta ao `Abrir` o que ESTE disco faz, e exige que a lista diga o mesmo.
			// E O DONO DELE NO MUNDO (um corpo posto a mao, com a conta em minusculas, como a loja a escreve): onde o login enxerga o
			// arquivo, a lista tem de marca-lo como online -- quem esta na conta e procurado pelo nome da loja, e nao pelo do disco.
			File.WriteAllBytes(caminhoDaCaixa, cortada);
			semConta = new ServerPlayer
			{
				Id = _nextId++, Peer = null, Name = "Dono da Caixa da Bancada", Race = "Human", Genero = "Male", Idade = 25,
				Zone = ZoneKey.Interior("BancadaDoLogin", 1), Conta = deCaixa.ToLowerInvariant(), Slot = -1,
				Ficha = new Fighter { Race = "Human", BP = 100 }, Livro = new Jandirus.Core.Skills.SkillBook(),
			};
			_players[semConta.Id] = semConta;
			List<string> contasComACaixa = NoTerminal("contas");
			_players.Remove(semConta.Id);
			semConta = null;
			bool oLoginVeACaixa = loja.Abrir(deCaixa.ToLowerInvariant(), out _, out _) == AccountStore.Leitura.Ilegivel;
			bool aListaMarcaACaixa = contasComACaixa.Any(l => l.StartsWith($"  {deCaixa}.json  [ILEGIVEL]"));
			bool aCaixaSaiOnline = contasComACaixa.Any(l => l.StartsWith($"  {deCaixa}.json{comecoOnline}"));
			File.Delete(caminhoDaCaixa);
			AfirmarLgn("L4u. (guarda) o arquivo SOLTO, de nome que conta nenhuma abre (a copia que alguem deixou na pasta), e os dois que abrem sem nome de conta continuam fora do `admins`, do pacote do painel e do log: nao sao conta ilegivel (no `contas` eles saem a parte, marcados: a L6)",
				File.Exists(caminhoDoSolto) && new[] { solto, AccountStore.NomeDeArquivo(LgnOca), AccountStore.NomeDeArquivo(LgnNula) }.All(deFora =>
					!adminsAgora.Any(l => l.Contains(deFora)) && !Encoding.UTF8.GetString(pacote.Bytes).Contains(deFora)
					&& !noLogDoContas.Any(l => l.Contains(deFora))),
				$"'{solto}.json' na pasta: {File.Exists(caminhoDoSolto)}");
			AfirmarLgn("L4v. o arquivo de nome com MAIUSCULA e marcado exatamente quando o login o enxerga neste disco (no Windows, que junta maiusculas e minusculas, sim; no Linux, nao): a lista e o login dizem o mesmo -- e, marcado, sai como online com o dono dele no mundo",
				aListaMarcaACaixa == oLoginVeACaixa && (!OperatingSystem.IsWindows() || oLoginVeACaixa) && aCaixaSaiOnline == oLoginVeACaixa,
				$"o login enxerga: {oLoginVeACaixa}; a lista marca: {aListaMarcaACaixa}; como online: {aCaixaSaiOnline}");

			// SEM ARQUIVO DE CONTA ILEGIVEL NENHUM: a saida do dono regravou a conta cortada, e a bancada tira os outros dois (os dois que
			// abrem sem nome e o solto ficam). E, com uma conta que abre promovida, a linha dos administradores volta a ser a de sempre.
			File.Delete(Caminho(LgnComprida));
			File.Delete(Caminho(LgnNull));
			List<string> contasLimpa = [], adminsLimpa = [];
			PacoteLgn pacoteLimpo = default;
			List<string> noLogLimpo = NoLog(() => { contasLimpa = NoTerminal("contas"); adminsLimpa = NoTerminal("admins"); pacoteLimpo = OPacote(); });
			List<string> contasLimpaAntes = ComoAntes(() => NoTerminal("contas")), adminsLimpaAntes = ComoAntes(() => NoTerminal("admins"));
			PacoteLgn pacoteLimpoAntes = ComoAntes(OPacote);
			AfirmarLgn("L4w. (guarda) SEM arquivo de conta ilegivel na pasta, o `admins` e o pacote do painel sao os de antes -- linha a linha e byte a byte, acabando onde a lista acaba -- e nada vai pro log; no `contas`, as linhas de conta sao as de antes, sem marca de ilegivel nem a linha do log, e depois delas ha so tres linhas a mais (as dos dois que abrem sem nome e do solto: a L6g confere quais)",
				qSaiuDeNovo && loja.Abrir(LgnQuebra, out _, out _) == AccountStore.Leitura.Lida && File.Exists(Caminho(LgnOca)) && File.Exists(caminhoDoSolto)
				&& contasLimpaAntes.Count >= 2 && contasLimpa.Count == contasLimpaAntes.Count + aParteDaMontagem.Length
				&& contasLimpa.Skip(1).Take(contasLimpaAntes.Count - 1).SequenceEqual(contasLimpaAntes.Skip(1)) && adminsLimpa.SequenceEqual(adminsLimpaAntes)
				&& pacoteLimpo.Bytes.AsSpan().SequenceEqual(pacoteLimpoAntes.Bytes) && pacoteLimpo.Fim == pacoteLimpo.Bytes.Length
				&& noLogLimpo.Count == 0 && !contasLimpa.Any(l => l.Contains("ILEGIVEL")),
				$"\"{(contasLimpa.Count > 0 ? contasLimpa[0] : "")}\"; o pacote: {pacoteLimpo.Bytes.Length} bytes (antes {pacoteLimpoAntes.Bytes.Length}); linhas no log: {noLogLimpo.Count}");
			File.WriteAllBytes(Caminho(LgnNull), "null"u8.ToArray());
			List<string> promoveu = NoTerminal($"admin {LgnVizinha}");
			List<string> adminsComUma = NoTerminal("admins"), adminsComUmaAntes = ComoAntes(() => NoTerminal("admins"));
			NoTerminal($"desadmin {LgnVizinha}");
			AfirmarLgn("L4x. com uma conta que abre marcada administradora, a linha dos administradores e a de antes, e a dos arquivos ilegiveis vem depois dela",
				promoveu.Any(f => f.Contains("agora e administradora")) && adminsComUmaAntes.Count == 1 && adminsComUmaAntes[0].StartsWith($"administradores (1): {LgnVizinha}")
				&& adminsComUma.Count == 2 && adminsComUma[0] == adminsComUmaAntes[0] && adminsComUma[1] == $"{naoDaPraSaber}{doNull}.json -- o motivo esta em `contas`.",
				Falas(adminsComUma));

			// ============================================================ L5) o aviso antigo da varredura, que as listas repetiam
			GD.Print("[login] -- L5) o aviso `[store] conta ilegivel` da varredura da pasta: as tres listas nao o repetem mais (2026-11-24, o pedido 247) --");
			const string avisoDaLoja = "[store] conta ilegivel";
			// QUATRO ARQUIVOS QUE A VARREDURA NAO LE, e de que por isso ela avisa: a conta cortada da prova, o solto (cortado tambem: nao e
			// de conta nenhuma) e dois que ABREM pro login e estouram na varredura (`"Conta": null`: o que esta familia poe e o que a L1
			// deixou na pasta). O `null` da L4 fica: a varredura o pula calada, e a lista o marca.
			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			File.WriteAllBytes(Caminho(LgnOca), "{\"Conta\": null}"u8.ToArray());
			string[] naoLidos = [arquivoDaQuebra, solto + ".json", arquivoDaOca, AccountStore.NomeDeArquivo(LgnNula) + ".json"];
			// O QUE UM GESTO ESCREVEU NA SAIDA DE ERRO DO PROCESSO -- a de verdade, que e onde a loja avisa --, so as linhas do aviso dela.
			List<string> NaSaidaDeErro(Action gesto)
			{
				TextWriter deAntes = Console.Error;
				var captura = new StringWriter();
				Console.SetError(captura);
				try { gesto(); }
				finally { Console.SetError(deAntes); }
				return [.. captura.ToString().Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.StartsWith(avisoDaLoja))];
			}
			int Vezes(List<string> linhas, string arquivo) => linhas.Count(l => l.Contains(arquivo + "'"));
			string PorArquivo(List<string> linhas) => $"{linhas.Count} linha(s): " + string.Join(", ", naoLidos.Select(arq => $"{arq} x{Vezes(linhas, arq)}"));

			// (2026-11-24, o pedido 248) A VARREDURA AVISA UMA VEZ por arquivo e motivo: a medida que precisa do aviso parte do zero.
			loja.EsquecerOsAvisosDeTeste();
			List<string> naVarredura = NaSaidaDeErro(() => loja.Todas());
			int porVarredura = naVarredura.Count;
			AfirmarLgn("(montagem L5) a varredura de sempre, a que nao e lista, avisa uma vez de cada arquivo que nao le, e sao so os quatro: a conta cortada, o solto e os dois que estouram na varredura",
				porVarredura == naoLidos.Length && naoLidos.All(arq => Vezes(naVarredura, arq) == 1),
				PorArquivo(naVarredura));

			ComoAntes(() => NoTerminal("contas"));   // as listas esquecem o que anotaram: a linha do log da conta cortada sai de novo
			List<string> nasListas = [], contasDaL5 = [];
			List<string> noLogDaL5 = NoLog(() => nasListas = NaSaidaDeErro(() => { contasDaL5 = NoTerminal("contas"); NoTerminal("admins"); OPacote(); }));
			AfirmarLgn("L5a. as TRES LISTAS (o `contas`, o `admins` e a do painel) nao escrevem mais o aviso da varredura na saida de erro -- nenhuma linha --, e continuam dizendo elas mesmas o que ha: a conta cortada sai marcada no `contas`, e a linha da conta ilegivel vai pro log",
				nasListas.Count == 0 && contasDaL5.Any(l => l.StartsWith($"  {arquivoDaQuebra}{comeco}"))
				&& noLogDaL5.Count(l => l.Contains($"o arquivo {arquivoDaQuebra} nao abre")) == 1,
				$"na saida de erro: {PorArquivo(nasListas)}; linhas de conta ilegivel no log: {noLogDaL5.Count}");

			List<string> nasListasAntes;
			AccountStore.AvisoACadaListaDeTeste = true;
			try { nasListasAntes = NaSaidaDeErro(() => { NoTerminal("contas"); NoTerminal("admins"); OPacote(); }); }
			finally { AccountStore.AvisoACadaListaDeTeste = false; }
			AfirmarLgn("L5b. CONTRA-EXEMPLO (defeito injetado: a varredura das listas avisa como antes, o jogo de antes): as tres listas escrevem o aviso de cada arquivo, uma vez POR LISTA -- tres vezes cada um -- a regua REPROVA",
				naoLidos.All(arq => Vezes(nasListasAntes, arq) == 3) && nasListasAntes.Count == 3 * naoLidos.Length,
				PorArquivo(nasListasAntes));

			// ---- (2026-11-24, o pedido 248) AS OUTRAS VARREDURAS AVISAM UMA VEZ por arquivo e motivo
			loja.EsquecerOsAvisosDeTeste();
			List<string> aPrimeira = NaSaidaDeErro(() => loja.Todas());
			List<string> aSegunda = NaSaidaDeErro(() => loja.Todas());
			List<string> naBusca = NaSaidaDeErro(() => NoTerminal("calar Ninguem Com Este Nome Da Bancada"));
			List<string> nasQueCitam = NaSaidaDeErro(() => loja.QueCitam($"\"{LgnQuebra}\""));
			AfirmarLgn("L5c. as OUTRAS varreduras avisam UMA VEZ de cada arquivo que nao leem: a primeira avisa dos quatro, e a seguinte, a busca por nome de personagem de um comando de admin e a das contas que citam um texto (a da reciclagem de vaga) nao repetem nenhum",
				aPrimeira.Count == naoLidos.Length && naoLidos.All(arq => Vezes(aPrimeira, arq) == 1)
				&& aSegunda.Count == 0 && naBusca.Count == 0 && nasQueCitam.Count == 0,
				$"a primeira: {PorArquivo(aPrimeira)}; a segunda: {aSegunda.Count}; a busca por personagem: {naBusca.Count}; as que citam: {nasQueCitam.Count}");
			loja.EsquecerOsAvisosDeTeste();
			List<string> citamPrimeiro = NaSaidaDeErro(() => loja.QueCitam($"\"{LgnQuebra}\""));
			List<string> eDepoisAInteira = NaSaidaDeErro(() => loja.Todas());
			AfirmarLgn("L5d. ...venha de que varredura vier: do zero, a das contas que citam o texto avisa dos dois arquivos cortados (so eles o trazem), e a varredura inteira, em seguida, so dos outros dois",
				citamPrimeiro.Count == 2 && Vezes(citamPrimeiro, arquivoDaQuebra) == 1 && Vezes(citamPrimeiro, solto + ".json") == 1
				&& eDepoisAInteira.Count == 2 && Vezes(eDepoisAInteira, arquivoDaOca) == 1 && Vezes(eDepoisAInteira, arquivoDaNula) == 1,
				$"as que citam: {PorArquivo(citamPrimeiro)}; a inteira depois: {PorArquivo(eDepoisAInteira)}");
			loja.EsquecerOsAvisosDeTeste();
			NoTerminal("contas");
			List<string> depoisDeUmaLista = NaSaidaDeErro(() => loja.Todas());
			NoTerminal("admins");
			List<string> depoisDeOutraLista = NaSaidaDeErro(() => loja.Todas());
			AfirmarLgn("L5j. as LISTAS nao gastam o aviso das outras varreduras nem o trazem de volta: do zero, depois de um `contas`, a varredura avisa dos quatro; depois de mais uma lista, a seguinte continua calada",
				depoisDeUmaLista.Count == naoLidos.Length && naoLidos.All(arq => Vezes(depoisDeUmaLista, arq) == 1) && depoisDeOutraLista.Count == 0,
				$"depois do `contas`: {PorArquivo(depoisDeUmaLista)}; depois do `admins`: {depoisDeOutraLista.Count}");

			List<string> antesDaPrimeira, antesDaSegunda, antesNaBusca;
			loja.EsquecerOsAvisosDeTeste();
			AccountStore.AvisoACadaVarreduraDeTeste = true;
			try
			{
				antesDaPrimeira = NaSaidaDeErro(() => loja.Todas());
				antesDaSegunda = NaSaidaDeErro(() => loja.Todas());
				antesNaBusca = NaSaidaDeErro(() => NoTerminal("calar Ninguem Com Este Nome Da Bancada"));
			}
			finally { AccountStore.AvisoACadaVarreduraDeTeste = false; }
			AfirmarLgn("L5e. CONTRA-EXEMPLO (defeito injetado: a varredura avisa toda vez, o jogo de antes): a segunda varredura e a busca por nome de personagem de um comando de admin repetem o aviso dos quatro arquivos -- a regua REPROVA",
				antesDaPrimeira.Count == naoLidos.Length && antesDaSegunda.Count == naoLidos.Length && antesNaBusca.Count == naoLidos.Length
				&& naoLidos.All(arq => Vezes(antesDaSegunda, arq) == 1 && Vezes(antesNaBusca, arq) == 1),
				$"a primeira: {antesDaPrimeira.Count}; a segunda: {PorArquivo(antesDaSegunda)}; a busca por personagem: {PorArquivo(antesNaBusca)}");

			// CONSERTADO E ESTRAGADO DE NOVO; OUTRO MOTIVO; APAGADO E POSTO DE NOVO.
			loja.EsquecerOsAvisosDeTeste();
			NaSaidaDeErro(() => loja.Todas());
			File.WriteAllBytes(Caminho(LgnQuebra), boa);
			List<string> comAContaBoa = NaSaidaDeErro(() => loja.Todas());
			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			List<string> estragadaDeNovo = NaSaidaDeErro(() => loja.Todas());
			List<string> eCaladaDeNovo = NaSaidaDeErro(() => loja.Todas());
			AfirmarLgn("L5f. CONSERTADO o arquivo e ESTRAGADO DE NOVO pelo mesmo motivo, o aviso volta -- uma vez, e so o dele",
				comAContaBoa.Count == 0 && estragadaDeNovo.Count == 1 && Vezes(estragadaDeNovo, arquivoDaQuebra) == 1 && eCaladaDeNovo.Count == 0,
				$"consertado: {comAContaBoa.Count}; estragado de novo: {PorArquivo(estragadaDeNovo)}; na varredura seguinte: {eCaladaDeNovo.Count}");
			File.WriteAllBytes(Caminho(LgnQuebra), "isto nao e uma conta"u8.ToArray());
			List<string> comOutroMotivo = NaSaidaDeErro(() => loja.Todas());
			List<string> eOutraVezCalada = NaSaidaDeErro(() => loja.Todas());
			AfirmarLgn("L5g. com OUTRO motivo o aviso do arquivo sai de novo -- uma vez",
				comOutroMotivo.Count == 1 && Vezes(comOutroMotivo, arquivoDaQuebra) == 1 && !comOutroMotivo.SequenceEqual(estragadaDeNovo) && eOutraVezCalada.Count == 0,
				$"com outro motivo: {PorArquivo(comOutroMotivo)}; na varredura seguinte: {eOutraVezCalada.Count}");
			File.Delete(caminhoDoSolto);
			List<string> semOSolto = NaSaidaDeErro(() => loja.Todas());
			File.WriteAllBytes(caminhoDoSolto, cortada);
			List<string> oSoltoDeVolta = NaSaidaDeErro(() => loja.Todas());
			AfirmarLgn("L5h. APAGADO o arquivo e POSTO DE NOVO com o mesmo estrago, o aviso dele volta: a varredura inteira esquece de quem saiu da pasta",
				semOSolto.Count == 0 && oSoltoDeVolta.Count == 1 && Vezes(oSoltoDeVolta, solto + ".json") == 1,
				$"sem o arquivo: {semOSolto.Count}; posto de novo: {PorArquivo(oSoltoDeVolta)}");
			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			NaSaidaDeErro(() => loja.Todas());   // avisada pelo motivo do corte
			File.WriteAllBytes(Caminho(LgnQuebra), "{}"u8.ToArray());
			List<string> abrindoSemNome = NaSaidaDeErro(() => loja.Todas());
			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			List<string> cortadaDepoisDeAbrir = NaSaidaDeErro(() => loja.Todas());
			AfirmarLgn("L5k. ...e o arquivo que passa a ABRIR SEM NOME de conta (`{}`: a varredura o le e o deixa de fora, calada) tambem deixa de estar avisado: cortado de novo pelo mesmo motivo, o aviso dele volta",
				abrindoSemNome.Count == 0 && cortadaDepoisDeAbrir.Count == 1 && Vezes(cortadaDepoisDeAbrir, arquivoDaQuebra) == 1,
				$"abrindo sem nome: {abrindoSemNome.Count}; cortado de novo: {PorArquivo(cortadaDepoisDeAbrir)}");
			List<string> noCarregar = NaSaidaDeErro(() => loja.Carregar(LgnQuebra)), noCarregarDeNovo = NaSaidaDeErro(() => loja.Carregar(LgnQuebra));
			AfirmarLgn("L5i. (guarda) o `Carregar` de UMA conta de arquivo ilegivel continua avisando a cada chamada: nao e varredura, e o aviso de quem pede a conta pelo nome",
				noCarregar.Count == 1 && noCarregarDeNovo.Count == 1 && noCarregar[0].StartsWith($"{avisoDaLoja} '{LgnQuebra}': "),
				$"{noCarregar.Count} e {noCarregarDeNovo.Count} linha(s)" + (noCarregar.Count > 0 ? $": {noCarregar[0]}" : ""));

			// ============================================================ L6) o `contas` mostra tambem o arquivo solto e o que abre sem nome
			GD.Print("[login] -- L6) o `contas` do terminal mostra tambem o arquivo solto e o que abre sem nome de conta (2026-11-25, o pedido 249) --");
			// AS TRES LINHAS A PARTE DA MONTAGEM DA L4 (com tres arquivos de conta que nao abrem na pasta): o solto, cortado como a conta
			// da prova -- os mesmos bytes, o mesmo motivo --, e os dois que abrem sem nome de conta.
			string[] linhasAParteDaMontagem =
			[
				$"  {solto}.json{comecoDoSolto}e ele nao abre como conta: {motivoDoCorte}",
				$"  {arquivoDaNula}{semNomeDeConta}",
				$"  {arquivoDaOca}{semNomeDeConta}",
			];
			List<string> doFimDaMontagem = [.. contasAgora.Skip(1 + n + marcados.Length)];
			AfirmarLgn("L6a. no TERMINAL, o `contas` mostra tambem o arquivo SOLTO, de nome que conta nenhuma abre (a copia que alguem deixou na pasta): marcado, e com o motivo de ele nao abrir -- o mesmo da conta cortada, que tem os mesmos bytes",
				motivoDoCorte.Length > 0 && contasAgora.Contains(linhasAParteDaMontagem[0]),
				Falas([.. contasAgora.Where(l => l.Contains(solto))]));
			AfirmarLgn("L6b. ...e o arquivo de conta que ABRE com a conta NULA (`\"Conta\": null`): marcado [SEM NOME]",
				contasAgora.Contains(linhasAParteDaMontagem[1]),
				Falas([.. contasAgora.Where(l => l.Contains(arquivoDaNula))]));
			AfirmarLgn("L6c. ...e o que abre VAZIO (`{}`): marcado [SEM NOME] tambem",
				contasAgora.Contains(linhasAParteDaMontagem[2]),
				Falas([.. contasAgora.Where(l => l.Contains(arquivoDaOca))]));
			AfirmarLgn("L6d. os tres saem no FIM da lista, em ordem de nome: logo depois dos arquivos de conta que nao abrem e antes da linha do log",
				doFimDaMontagem.Take(aParteDaMontagem.Length).SequenceEqual(linhasAParteDaMontagem) && doFimDaMontagem.Count == aParteDaMontagem.Length + 1,
				Falas(doFimDaMontagem));
			AfirmarLgn("L6e. CONTRA-EXEMPLO (defeito injetado: o solto e o sem nome so de fora, o jogo de antes): o `contas` e o cabecalho do pedido 246, as contas, os tres arquivos que nao abrem e a linha do log -- sem marca de solto nem de sem nome, e os tres arquivos em lugar nenhum -- a regua REPROVA",
				contasSemOsAParte.Count == contasAgora.Count - aParteDaMontagem.Length
				&& contasSemOsAParte[0] == $"-- {n} conta(s), e {marcados.Length} arquivo(s) de conta que NAO ABRE(M) (no fim da lista) --"
				&& !contasSemOsAParte.Any(l => l.Contains("[SOLTO]") || l.Contains("[SEM NOME]") || aParteDaMontagem.Any(arq => l.Contains(arq))),
				$"\"{(contasSemOsAParte.Count > 0 ? contasSemOsAParte[0] : "")}\" e {contasSemOsAParte.Count - 1} linha(s)");
			AfirmarLgn("L6f. ...e tirando o cabecalho e as tres linhas, o `contas` de agora e o de antes, linha a linha: as contas, os arquivos que nao abrem e a linha do log nao mudam",
				contasAgora.Skip(1).Where(l => !linhasAParteDaMontagem.Contains(l)).SequenceEqual(contasSemOsAParte.Skip(1)),
				$"{contasAgora.Count} linha(s) agora, {contasSemOsAParte.Count} antes");
			AfirmarLgn("L6g. SEM arquivo de conta ilegivel na pasta (a lista da L4w), o cabecalho conta so as contas e os tres arquivos a parte, as linhas deles fecham a lista, e a linha do log -- a do que fazer com conta ilegivel -- nao sai",
				contasLimpa.Count > aParteDaMontagem.Length
				&& contasLimpa[0] == $"-- {contasLimpaAntes.Count - 1} conta(s), e {aParteDaMontagem.Length} arquivo(s) SOLTO(S), SEM NOME ou de OUTRO NOME (no fim da lista) --"
				&& contasLimpa.TakeLast(aParteDaMontagem.Length).SequenceEqual(linhasAParteDaMontagem),
				Falas([.. contasLimpa.Take(1).Concat(contasLimpa.TakeLast(aParteDaMontagem.Length))]));

			// O PALCO DA L6: sem arquivo de conta ilegivel (a conta da prova volta a abrir, o `null` sai), o `{}` de volta, e mais tres
			// arquivos -- DUAS COPIAS SAUDAVEIS da conta da prova (os bytes dela: abrem, com a conta dela dentro), uma de nome SOLTO e
			// outra de nome que uma conta abre, e um solto que abre sem nome de conta.
			string caminhoDoSoltoBom = Path.Combine(loja.Pasta, LgnSoltoBom + ".json"), caminhoDoSoltoOco = Path.Combine(loja.Pasta, LgnSoltoOco + ".json");
			string arquivoDaGemea = AccountStore.NomeDeArquivo(LgnGemea) + ".json";
			soltosDaBancada.Add(caminhoDoSoltoBom);
			soltosDaBancada.Add(caminhoDoSoltoOco);
			File.WriteAllBytes(Caminho(LgnQuebra), boa);
			File.Delete(Caminho(LgnNull));
			File.WriteAllBytes(Caminho(LgnOca), "{}"u8.ToArray());
			File.WriteAllBytes(caminhoDoSolto, cortada);
			int contasSemACopia = loja.Todas().Count;
			// (pedido 250) o `admins` e o pacote do painel ANTES de as copias entrarem na pasta: e com eles que os do palco se comparam
			List<string> adminsSemAsCopias = NoTerminal("admins");
			PacoteLgn pacoteSemAsCopias = OPacote();
			// ...e a copia de nome que uma conta abre vai MARCADA ADMINISTRADORA (a conta de verdade nao e): a marca de uma copia velha
			// nao pode valer na lista dos administradores.
			byte[] semAMarca = "\"Admin\": false"u8.ToArray();
			int ondeAMarca = boa.AsSpan().IndexOf(semAMarca);
			byte[] aGemeaAdmin = ondeAMarca < 0 ? boa : [.. boa[..ondeAMarca], .. "\"Admin\": true"u8, .. boa[(ondeAMarca + semAMarca.Length)..]];
			File.WriteAllBytes(caminhoDoSoltoBom, boa);
			File.WriteAllBytes(Caminho(LgnGemea), aGemeaAdmin);
			File.WriteAllBytes(caminhoDoSoltoOco, "{}"u8.ToArray());
			loja.Todas(out List<AccountStore.ArquivoIlegivel> ilegiveisDoPalco);
			int contasComAsCopias = contasSemACopia + 2;   // o que o jogo de antes do 250 conta: cada copia como mais uma conta
			AfirmarLgn("(montagem L6) a pasta fica sem arquivo de conta ilegivel, com a conta da prova abrindo (e sem a marca de administradora), os dois arquivos de conta que abrem sem nome, DUAS copias saudaveis da conta da prova (uma de nome solto, e uma de nome que uma conta abre, marcada administradora) e dois soltos, o cortado e um que abre sem nome de conta",
				ilegiveisDoPalco.Count == 0 && loja.Abrir(LgnQuebra, out AccountSave? aDaProva, out _) == AccountStore.Leitura.Lida && aDaProva is { Admin: false }
				&& contasSemACopia >= 2 && File.Exists(Caminho(LgnOca)) && Intacta(LgnNula, nulaNoDisco) && ondeAMarca >= 0
				&& loja.Abrir(LgnGemea, out AccountSave? aGemea, out _) == AccountStore.Leitura.Lida && aGemea is { Conta: LgnQuebra, Admin: true },
				$"{contasSemACopia} conta(s) antes das copias; arquivos de conta ilegiveis: {ilegiveisDoPalco.Count}; a marca no arquivo: {ondeAMarca >= 0}");
			// (2026-11-25, o pedido 251) AS DUAS VARREDURAS QUE NAO SAO LISTA: a da pasta inteira e a das contas que citam um texto.
			T SoNasListas<T>(Func<T> gesto)
			{
				AccountStore.CopiaSaudavelSoSaiDasListasDeTeste = true;
				try { return gesto(); }
				finally { AccountStore.CopiaSaudavelSoSaiDasListasDeTeste = false; }
			}
			List<AccountSave> naPastaInteira = loja.Todas(), nasQueCitamAProva = loja.QueCitam($"\"{LgnQuebra}\"");
			List<AccountSave> naPastaInteiraAntes = SoNasListas(() => loja.Todas()), nasQueCitamAProvaAntes = SoNasListas(() => loja.QueCitam($"\"{LgnQuebra}\""));
			AfirmarLgn("L6z. EM TODA VARREDURA: as duas que nao sao lista -- a da pasta inteira (a das buscas por personagem e da faxina da subida) e a das contas que citam um texto (a da reciclagem de vaga) -- tambem nao leem a copia saudavel como conta: a conta da prova sai UMA vez em cada, e a pasta inteira tem as contas de antes das copias",
				naPastaInteira.Count == contasSemACopia && naPastaInteira.Count(c => c.Conta == LgnQuebra) == 1
				&& nasQueCitamAProva.Count(c => c.Conta == LgnQuebra) == 1,
				$"{contasSemACopia} conta(s) antes das copias, {naPastaInteira.Count} com elas na pasta inteira; da prova: {naPastaInteira.Count(c => c.Conta == LgnQuebra)} e {nasQueCitamAProva.Count(c => c.Conta == LgnQuebra)}");
			AfirmarLgn("L6za. CONTRA-EXEMPLO (defeito injetado: a copia so sai das listas, o jogo de antes do pedido 251): as duas varreduras leem cada copia como mais uma conta -- tres da conta da prova em cada -- a regua REPROVA",
				naPastaInteiraAntes.Count == contasComAsCopias && naPastaInteiraAntes.Count(c => c.Conta == LgnQuebra) == 3
				&& nasQueCitamAProvaAntes.Count(c => c.Conta == LgnQuebra) == 3,
				$"na pasta inteira: {naPastaInteiraAntes.Count} conta(s), {naPastaInteiraAntes.Count(c => c.Conta == LgnQuebra)} da prova; nas que citam: {nasQueCitamAProvaAntes.Count(c => c.Conta == LgnQuebra)}");

			ComoAntes(() => NoTerminal("contas"));   // as listas esquecem o que ja anotaram no log: a medida do log parte do zero
			List<string> contasDoPalco = [], naSaidaDoPalco = [];
			int reabertosDoPalco0 = AccountStore.ArquivosReabertosEmVarredura;
			List<string> noLogDoPalco = NoLog(() => naSaidaDoPalco = NaSaidaDeErro(() => contasDoPalco = NoTerminal("contas")));
			int reabertosDoPalco = AccountStore.ArquivosReabertosEmVarredura - reabertosDoPalco0;
			List<string> contasDoPalcoAntes = SemOsAParte(() => NoTerminal("contas"));
			// O JOGO DE ANTES DO PEDIDO 250 (o defeito ligado): a copia saudavel sai como mais uma linha da conta, nas tres listas.
			T ComACopiaComoConta<T>(Func<T> lista)
			{
				AccountStore.CopiaSaudavelSaiComoContaDeTeste = true;
				try { return lista(); }
				finally { AccountStore.CopiaSaudavelSaiComoContaDeTeste = false; }
			}
			List<string> contasComACopiaComoConta = ComACopiaComoConta(() => NoTerminal("contas"));
			List<string> adminsComACopiaComoConta = ComACopiaComoConta(() => NoTerminal("admins"));
			PacoteLgn pacoteComACopiaComoConta = ComACopiaComoConta(OPacote);
			// (a conta que a copia traz dentro, como a linha a diz: o arquivo desse nome -- o da conta da prova --, se ele esta na pasta, e
			// que a copia nao entra na lista como conta)
			string aDaProvaEsta = $"a conta '{LgnQuebra}' (o arquivo desse nome, {arquivoDaQuebra}, esta na pasta), e nao entra na lista como conta";
			string aDaProvaNaoEsta = $"a conta '{LgnQuebra}' (o arquivo desse nome, {arquivoDaQuebra}, NAO esta na pasta), e nao entra na lista como conta";
			string[] linhasDoPalco =
			[
				$"  {LgnSoltoBom}.json{comecoDoSolto}ele traz dentro {aDaProvaEsta}",
				$"  {solto}.json{comecoDoSolto}e ele nao abre como conta: {motivoDoCorte}",
				$"  {LgnSoltoOco}.json{comecoDoSolto}ele abre, e nao traz nome de conta dentro",
				$"  {arquivoDaGemea}  [OUTRO NOME]  -- traz dentro {aDaProvaEsta}",
				$"  {arquivoDaNula}{semNomeDeConta}",
				$"  {arquivoDaOca}{semNomeDeConta}",
			];
			AfirmarLgn("L6h. o SOLTO que ABRE e traz uma conta dentro (a copia saudavel de nome solto) ganha a linha dele, dizendo que conta e, qual e o arquivo desse nome e que ele esta na pasta, e que a copia nao entra na lista como conta",
				contasDoPalco.Contains(linhasDoPalco[0]),
				Falas([.. contasDoPalco.Where(l => l.Contains(LgnSoltoBom))]));
			AfirmarLgn("L6i. ...e o SOLTO que abre SEM NOME de conta diz isso",
				contasDoPalco.Contains(linhasDoPalco[2]),
				Falas([.. contasDoPalco.Where(l => l.Contains(LgnSoltoOco))]));
			AfirmarLgn("L6j. a copia saudavel de nome que uma conta abre -- o arquivo de conta que traz dentro a conta de OUTRO arquivo -- sai marcada [OUTRO NOME], dizendo que conta traz, qual e o arquivo desse nome e que ele esta na pasta, e que a copia nao entra na lista como conta",
				contasDoPalco.Contains(linhasDoPalco[3]),
				Falas([.. contasDoPalco.Where(l => l.Contains(arquivoDaGemea))]));
			AfirmarLgn("L6k. sem conta ilegivel na pasta, o cabecalho conta as contas (as copias nao contam) e os seis arquivos a parte, que fecham a lista em ordem de nome (os soltos, de maiuscula, primeiro)",
				contasDoPalco.Count == 1 + contasSemACopia + linhasDoPalco.Length
				&& contasDoPalco[0] == $"-- {contasSemACopia} conta(s), e {linhasDoPalco.Length} arquivo(s) SOLTO(S), SEM NOME ou de OUTRO NOME (no fim da lista) --"
				&& contasDoPalco.TakeLast(linhasDoPalco.Length).SequenceEqual(linhasDoPalco),
				Falas([.. contasDoPalco.Take(1).Concat(contasDoPalco.TakeLast(linhasDoPalco.Length))]));
			int daProvaAgora = contasDoPalco.Count(l => l.StartsWith($"  {LgnQuebra}  ")), daProvaAntes = contasComACopiaComoConta.Count(l => l.StartsWith($"  {LgnQuebra}  "));
			AfirmarLgn("L6l. as COPIAS SAUDAVEIS NAO SAEM MAIS COMO CONTA no `contas`: com as duas copias da conta da prova na pasta ha UMA linha dela, a do arquivo dela -- e as linhas de conta sao as mesmas com ou sem os arquivos a parte",
				daProvaAgora == 1 && contasDoPalcoAntes.Count == 1 + contasSemACopia && contasDoPalcoAntes[0] == $"-- {contasSemACopia} conta(s) --"
				&& contasDoPalco.Skip(1).Take(contasSemACopia).SequenceEqual(contasDoPalcoAntes.Skip(1)),
				$"linhas da conta da prova: {daProvaAgora}; sem os arquivos a parte: \"{(contasDoPalcoAntes.Count > 0 ? contasDoPalcoAntes[0] : "")}\"");
			string adminsDeAgora = Falas(NoTerminal("admins"));
			PacoteLgn pacoteDeAgora = OPacote();
			AfirmarLgn("L6la. ...nem no `admins` -- a marca de administradora da copia nao vale: \"nenhuma conta e administradora ainda\" -- nem no pacote do painel, que traz a conta da prova UMA vez",
				adminsDeAgora.StartsWith("\"nenhuma conta e administradora ainda") && pacoteDeAgora.Nomes.Count == contasSemACopia
				&& pacoteDeAgora.Nomes.Count(nomeDeConta => nomeDeConta == LgnQuebra) == 1,
				$"o `admins`: {adminsDeAgora}; no pacote: {pacoteDeAgora.Nomes.Count} conta(s), {pacoteDeAgora.Nomes.Count(nomeDeConta => nomeDeConta == LgnQuebra)} da prova");
			AfirmarLgn("L6lb. CONTRA-EXEMPLO (defeito injetado: a copia saudavel sai como conta, o jogo de antes): o `contas` mostra TRES linhas da conta da prova e conta as copias no cabecalho, o `admins` diz que ela e administradora (a marca e da copia), e o pacote do painel a traz tres vezes -- a regua REPROVA",
				daProvaAntes == 3 && contasComACopiaComoConta.Count == 1 + contasComAsCopias + linhasDoPalco.Length
				&& contasComACopiaComoConta[0] == $"-- {contasComAsCopias} conta(s), e {linhasDoPalco.Length} arquivo(s) SOLTO(S), SEM NOME ou de OUTRO NOME (no fim da lista) --"
				&& adminsComACopiaComoConta.Count == 1 && adminsComACopiaComoConta[0] == $"administradores (1): {LgnQuebra}"
				&& pacoteComACopiaComoConta.Nomes.Count == contasComAsCopias && pacoteComACopiaComoConta.Nomes.Count(nomeDeConta => nomeDeConta == LgnQuebra) == 3,
				$"no `contas`: {daProvaAntes} linha(s) da prova, \"{(contasComACopiaComoConta.Count > 0 ? contasComACopiaComoConta[0] : "")}\"; o `admins`: {Falas(adminsComACopiaComoConta)}; no pacote: {pacoteComACopiaComoConta.Nomes.Count(nomeDeConta => nomeDeConta == LgnQuebra)} da prova");
			AfirmarLgn("L6m. nada vai pro LOG nem pra saida de erro por causa deles -- nao sao conta ilegivel --, com as listas partindo do zero (sem nada ja anotado), e nada e gravado: os seis arquivos e a conta da prova ficam byte a byte como estavam",
				noLogDoPalco.Count == 0 && naSaidaDoPalco.Count == 0
				&& File.ReadAllBytes(caminhoDoSoltoBom).AsSpan().SequenceEqual(boa) && File.ReadAllBytes(caminhoDoSolto).AsSpan().SequenceEqual(cortada)
				&& File.ReadAllBytes(caminhoDoSoltoOco).AsSpan().SequenceEqual("{}"u8) && File.ReadAllBytes(Caminho(LgnOca)).AsSpan().SequenceEqual("{}"u8)
				&& Intacta(LgnNula, nulaNoDisco) && Intacta(LgnGemea, aGemeaAdmin) && Intacta(LgnQuebra, boa),
				$"no log: {noLogDoPalco.Count}; na saida de erro: {naSaidaDoPalco.Count}");
			AfirmarLgn("L6n. a lista le a pasta UMA vez: so abre de novo os quatro arquivos que a varredura nao leu ou leu sem nome -- as copias saudaveis, que ela leu inteiras, nao",
				reabertosDoPalco == 4 && loja.Quantas() == contasSemACopia + 6,
				$"arquivos abertos de novo: {reabertosDoPalco} ({loja.Quantas()} arquivo(s) na pasta, {contasSemACopia} na lista)");

			int reabertosNoAdmins0 = AccountStore.ArquivosReabertosEmVarredura;
			List<string> adminsDoPalco = NoTerminal("admins");
			int reabertosNoAdmins = AccountStore.ArquivosReabertosEmVarredura - reabertosNoAdmins0;
			PacoteLgn pacoteDoPalco = OPacote();
			int reabertosNoPacote = AccountStore.ArquivosReabertosEmVarredura - reabertosNoAdmins0 - reabertosNoAdmins;
			string textoDoPacoteDoPalco = Encoding.UTF8.GetString(pacoteDoPalco.Bytes);
			string[] nomesAParteDoPalco = [LgnSoltoBom, solto, LgnSoltoOco, AccountStore.NomeDeArquivo(LgnGemea), AccountStore.NomeDeArquivo(LgnNula), AccountStore.NomeDeArquivo(LgnOca)];
			AfirmarLgn("L6o. (guarda) os arquivos a parte NAO MEXEM no `admins` nem no pacote do painel: com as duas copias e o solto que abre sem nome a mais na pasta, eles sao os de antes de esses tres entrarem (os outros tres ja estavam la: a L4u e a L4w), linha a linha e byte a byte; nenhum dos seis arquivos sai neles, o pacote acaba onde a lista de contas acaba, e nenhum dos dois abre um solto de novo (so os dois arquivos de conta que ficaram de fora)",
				adminsDoPalco.Count == 1 && !nomesAParteDoPalco.Any(fora => adminsDoPalco[0].Contains(fora) || textoDoPacoteDoPalco.Contains(fora))
				&& adminsDoPalco.SequenceEqual(adminsSemAsCopias) && pacoteDoPalco.Bytes.AsSpan().SequenceEqual(pacoteSemAsCopias.Bytes)
				&& pacoteDoPalco.Fim == pacoteDoPalco.Bytes.Length && pacoteDoPalco.Nomes.Count == contasSemACopia
				&& reabertosNoAdmins == 2 && reabertosNoPacote == 2,
				$"o `admins`: {Falas(adminsDoPalco)}; o pacote: {pacoteDoPalco.Nomes.Count} conta(s), {pacoteDoPalco.Bytes.Length} bytes; abertos de novo: {reabertosNoAdmins} e {reabertosNoPacote}");

			// A PASTA DE TRAS PRA FRENTE, como na L4t -- e o que a LOJA devolve, arquivo por arquivo.
			List<AccountStore.ArquivoAParte> aParteAoContrario = [];
			AccountStore.PastaAoContrarioDeTeste = true;
			try { loja.Todas(out _, aParteAoContrario); }
			finally { AccountStore.PastaAoContrarioDeTeste = false; }
			AccountStore.ArquivoAParte[] aParteDoPalco =
			[
				// (nome, solto, abre, a conta de dentro, o arquivo do nome dela esta na pasta, o motivo)
				new(LgnSoltoBom, true, true, LgnQuebra, true, ""), new(solto, true, false, "", false, motivoDoCorte),
				new(LgnSoltoOco, true, true, "", false, ""), new(AccountStore.NomeDeArquivo(LgnGemea), false, true, LgnQuebra, true, ""),
				new(AccountStore.NomeDeArquivo(LgnNula), false, true, "", false, ""), new(AccountStore.NomeDeArquivo(LgnOca), false, true, "", false, ""),
			];
			AfirmarLgn("L6p. (guarda) os arquivos a parte saem em ordem de nome venham como vierem da pasta: com a varredura de tras pra frente, a loja devolve os mesmos seis, na mesma ordem -- cada um com o que e (solto ou de conta), se abre, a conta que traz dentro, se o arquivo do nome dela esta na pasta, e o motivo",
				aParteAoContrario.SequenceEqual(aParteDoPalco),
				string.Join(", ", aParteAoContrario.Select(fora => $"{fora.Nome} ({(fora.Solto ? "solto" : "de conta")}; {(fora.Abre ? "abre" : "nao abre")}; conta '{fora.Conta}'{(fora.ODaContaNaPasta ? ", com o arquivo dela na pasta" : "")})")));
			// O CARACTERE DE CONTROLE, um campo por regua (linhas montadas a mao: no Windows da bancada o disco nao aceita nome assim).
			string comControleNoNome = LinhaDoArquivoAParte(new AccountStore.ArquivoAParte("Solto\r\nda Bancada", true, true, "", false, ""));
			string comControleNoMotivo = LinhaDoArquivoAParte(new AccountStore.ArquivoAParte("Solto da Bancada", true, false, "", false, "motivo\r\nquebrado\u0007"));
			string comControleNaConta = LinhaDoArquivoAParte(new AccountStore.ArquivoAParte("Solto da Bancada", true, true, "conta\nfalsa", true, ""));
			string comControleNaContaDaGemea = LinhaDoArquivoAParte(new AccountStore.ArquivoAParte("gemea_da_bancada", false, true, "conta\nfalsa", false, ""));
			string semMotivoNenhum = LinhaDoArquivoAParte(new AccountStore.ArquivoAParte("Solto da Bancada", true, false, "", false, ""));
			AfirmarLgn("L6q. (guarda) o NOME do arquivo solto perde o caractere de CONTROLE antes de ir pra lista (ele so existe no disco: no Linux pode trazer ate quebra de linha, e escreveria uma linha a mais no terminal)",
				comControleNoNome == $"  Solto??da Bancada.json{comecoDoSolto}ele abre, e nao traz nome de conta dentro",
				$"\"{comControleNoNome}\"");
			AfirmarLgn("L6r. (guarda) ...o MOTIVO de ele nao abrir tambem (ele pode repetir o que esta escrito dentro do arquivo)",
				comControleNoMotivo == $"  Solto da Bancada.json{comecoDoSolto}e ele nao abre como conta: motivo??quebrado?",
				$"\"{comControleNoMotivo}\"");
			AfirmarLgn("L6s. (guarda) ...e o nome da CONTA que o arquivo traz dentro tambem (e o que esta escrito dentro dele), no solto e no de outro nome -- o arquivo desse nome e dito como a loja o escreve, e a linha diz se ele esta ou NAO esta na pasta",
				comControleNaConta == $"  Solto da Bancada.json{comecoDoSolto}ele traz dentro a conta 'conta?falsa' (o arquivo desse nome, conta_falsa.json, esta na pasta), e nao entra na lista como conta"
				&& comControleNaContaDaGemea == "  gemea_da_bancada.json  [OUTRO NOME]  -- traz dentro a conta 'conta?falsa' (o arquivo desse nome, conta_falsa.json, NAO esta na pasta), e nao entra na lista como conta",
				$"\"{comControleNaConta}\" | \"{comControleNaContaDaGemea}\"");
			AfirmarLgn("L6t. (guarda) a linha do solto diz que ele NAO ABRE pelo campo `Abre` do registro (o que a loja respondeu: a L6p e a L6a prendem o lado dela), e nao pelo texto do motivo -- sem motivo nenhum, continua dizendo que ele nao abre",
				semMotivoNenhum == $"  Solto da Bancada.json{comecoDoSolto}e ele nao abre como conta: ",
				$"\"{semMotivoNenhum}\"");

			// O ARQUIVO SAUDAVEL DE NOME COM MAIUSCULA, que traz dentro a conta do mesmo nome em minusculas (como a loja a escreve). No
			// Windows ele E o arquivo dela -- o login o abre --: sai como a conta que e, sem linha a parte; no Linux e um solto que traz
			// uma conta (linha a parte, e fora das contas desde o pedido 250). A regua pergunta ao `Abrir` o que ESTE disco faz, como a L4v.
			byte[] aQuebraNoArquivo = Encoding.UTF8.GetBytes($"\"Conta\": \"{LgnQuebra}\"");
			int ondeAQuebra = boa.AsSpan().IndexOf(aQuebraNoArquivo);
			byte[] aCaixaBoa = ondeAQuebra < 0 ? [] : [.. boa[..ondeAQuebra], .. Encoding.UTF8.GetBytes($"\"Conta\": \"{deCaixa.ToLowerInvariant()}\""), .. boa[(ondeAQuebra + aQuebraNoArquivo.Length)..]];
			File.WriteAllBytes(caminhoDaCaixa, aCaixaBoa);
			List<string> contasComACaixaBoa = NoTerminal("contas");
			bool oLoginAbreACaixa = loja.Abrir(deCaixa.ToLowerInvariant(), out AccountSave? aCaixaAberta, out _) == AccountStore.Leitura.Lida
									&& aCaixaAberta is { Conta: "bancada_login_caixa" };
			bool aCaixaSaiAParte = contasComACaixaBoa.Any(l => l.StartsWith($"  {deCaixa}.json  "));
			int linhasDaContaDaCaixa = contasComACaixaBoa.Count(l => l.StartsWith($"  {deCaixa.ToLowerInvariant()}  "));
			File.Delete(caminhoDaCaixa);
			AfirmarLgn("L6u. (guarda) o arquivo SAUDAVEL de nome com MAIUSCULA, com a conta do mesmo nome dentro, sai como a conta que e -- uma linha, sem linha a parte -- exatamente quando o login o abre neste disco (no Windows, que junta maiusculas e minusculas, ele e o arquivo da conta); onde o login nao o abre (no Linux) e um solto: linha a parte, e fora das contas",
				ondeAQuebra >= 0 && deCaixa.ToLowerInvariant() == "bancada_login_caixa" && linhasDaContaDaCaixa == (oLoginAbreACaixa ? 1 : 0)
				&& aCaixaSaiAParte == !oLoginAbreACaixa && (!OperatingSystem.IsWindows() || oLoginAbreACaixa),
				$"o login abre: {oLoginAbreACaixa}; linha a parte: {aCaixaSaiAParte}; linhas da conta: {linhasDaContaDaCaixa}");

			// SEM O ARQUIVO DA CONTA DE DENTRO: quem renomeia o arquivo pra "zerar" a conta deixa na pasta so a copia. O arquivo da conta
			// da prova sai; as duas copias ficam -- e a conta NAO sai mais na lista (o login dela ja nao a abre): so as linhas marcadas.
			File.Delete(Caminho(LgnQuebra));
			List<string> contasSemADaProva = NoTerminal("contas");
			int daProvaSoComAsCopias = contasSemADaProva.Count(l => l.StartsWith($"  {LgnQuebra}  "));
			File.WriteAllBytes(Caminho(LgnQuebra), boa);
			AfirmarLgn("L6v. SEM o arquivo da conta de dentro na pasta (so as copias ficaram: o de quem renomeia o arquivo pra zerar a conta), a linha de cada copia diz que ele NAO esta na pasta -- e a conta nao sai na lista como conta: o cabecalho conta uma a menos",
				contasSemADaProva.Contains($"  {LgnSoltoBom}.json{comecoDoSolto}ele traz dentro {aDaProvaNaoEsta}")
				&& contasSemADaProva.Contains($"  {arquivoDaGemea}  [OUTRO NOME]  -- traz dentro {aDaProvaNaoEsta}")
				&& daProvaSoComAsCopias == 0 && contasSemADaProva.Count > 0 && contasSemADaProva[0].StartsWith($"-- {contasSemACopia - 1} conta(s), e ")
				&& Intacta(LgnQuebra, boa),
				$"linhas de conta da prova: {daProvaSoComAsCopias}; " + Falas([.. contasSemADaProva.Where(l => l.StartsWith("-- ") || l.Contains(LgnSoltoBom) || l.Contains(arquivoDaGemea))]));

			// SEM NENHUM DELES: os tres soltos, a copia de outro nome e os dois que abrem sem nome saem da pasta.
			foreach (string deFora in new[] { caminhoDoSolto, caminhoDoSoltoBom, caminhoDoSoltoOco, Caminho(LgnGemea), Caminho(LgnOca), Caminho(LgnNula) }) File.Delete(deFora);
			List<string> contasSemNenhum = NoTerminal("contas"), contasSemNenhumAntes = ComoAntes(() => NoTerminal("contas"));
			AfirmarLgn("L6w. (guarda) SEM arquivo solto, sem nome nem de outro nome na pasta (e sem conta ilegivel), o `contas` e o de antes, linha a linha: o cabecalho de sempre e uma linha por conta",
				contasSemNenhum.Count == 1 + contasSemACopia && contasSemNenhum[0] == $"-- {contasSemACopia} conta(s) --"
				&& contasSemNenhum.SequenceEqual(contasSemNenhumAntes),
				$"\"{(contasSemNenhum.Count > 0 ? contasSemNenhum[0] : "")}\" e {contasSemNenhum.Count - 1} linha(s)");

			// O ARQUIVO QUE MUDA ENTRE A LEITURA DA VARREDURA E A REABERTURA. A bancada o troca pelo gancho da loja, sem depender de relogio:
			// a conta da prova esta CORTADA quando a varredura a le e BOA quando e aberta de novo (o programa que a segurava soltou).
			File.WriteAllBytes(Caminho(LgnQuebra), cortada);
			List<string> comAQueVoltou = [];
			AccountStore.EntreALeituraEAReaberturaDeTeste = mexido => { if (Path.GetFileName(mexido) == arquivoDaQuebra) File.WriteAllBytes(mexido, boa); };
			try { comAQueVoltou = NoTerminal("contas"); }
			finally { AccountStore.EntreALeituraEAReaberturaDeTeste = null; }
			List<string> naListaSeguinte = NoTerminal("contas");
			AfirmarLgn("L6x. o arquivo de conta que a varredura NAO LEU e que abre COM NOME um instante depois (um programa o segurava) nao e conta ilegivel nem arquivo sem nome: fica so de fora desta lista, como sempre, e na seguinte e a conta de sempre",
				Intacta(LgnQuebra, boa) && comAQueVoltou.Count == contasSemACopia && comAQueVoltou[0] == $"-- {contasSemACopia - 1} conta(s) --"
				&& !comAQueVoltou.Any(l => l.StartsWith($"  {LgnQuebra}  ") || l.Contains(arquivoDaQuebra))
				&& naListaSeguinte.SequenceEqual(contasSemNenhum),
				$"nesta lista: \"{(comAQueVoltou.Count > 0 ? comAQueVoltou[0] : "")}\", com {comAQueVoltou.Count(l => l.Contains(arquivoDaQuebra))} linha(s) do arquivo; na seguinte: \"{(naListaSeguinte.Count > 0 ? naListaSeguinte[0] : "")}\"");
			// ...e o solto cortado que SAI DA PASTA nesse meio tempo.
			File.WriteAllBytes(caminhoDoSolto, cortada);
			List<string> comOQueSumiu = [];
			AccountStore.EntreALeituraEAReaberturaDeTeste = mexido => { if (Path.GetFileName(mexido) == solto + ".json") File.Delete(mexido); };
			try { comOQueSumiu = NoTerminal("contas"); }
			finally { AccountStore.EntreALeituraEAReaberturaDeTeste = null; }
			AfirmarLgn("L6y. ...e o arquivo que SAI DA PASTA entre a leitura e a reabertura nao sai na lista: ela e a de sempre",
				!File.Exists(caminhoDoSolto) && comOQueSumiu.SequenceEqual(contasSemNenhum),
				$"o arquivo ainda existe: {File.Exists(caminhoDoSolto)}; \"{(comOQueSumiu.Count > 0 ? comOQueSumiu[0] : "")}\" e {comOQueSumiu.Count - 1} linha(s)");

			// ============================================================ L7) a copia nao e conta pra quem GRAVA de volta
			GD.Print("[login] -- L7) a copia saudavel diante de quem le a pasta e GRAVA de volta: a reciclagem de vaga e a faxina da subida (2026-11-25, o pedido 251) --");
			// A COPIA VELHA da conta da prova, de nome que uma conta abre: a conta como era "antes" -- CALADA (a marca que so a copia tem)
			// e com um conhecido a mais, o de uma vaga VAZIA de uma conta que existe (a ficha que a faxina da subida tira, e a assinatura
			// que a reciclagem esquece). Feita pela propria loja: gravada no arquivo da conta e lida de la; a conta de verdade volta ao
			// que e (os bytes de sempre) antes de cada medida.
			string sigDaVagaVazia = ServerPlayer.AssinaturaDe(LgnVizinha, 2);
			byte[] aCopiaVelha = [];
			if (loja.Carregar(LgnQuebra) is { } velha && velha.Slots[0] is { } personagemVelho)
			{
				velha.Calada = true;
				personagemVelho.Social.Conhecidos[sigDaVagaVazia] = new Jandirus.Core.Social.Conhecido { Assinatura = sigDaVagaVazia, Nome = "Fantasma da Bancada" };
				loja.Gravar(velha);
				aCopiaVelha = File.ReadAllBytes(Caminho(LgnQuebra));
			}
			File.WriteAllBytes(Caminho(LgnQuebra), boa);
			// O QUE UM GRAVADOR DEIXA no disco com a copia velha na pasta: a conta de verdade e a copia byte a byte como estavam? E a conta
			// de verdade, relida, ficou com a marca da copia?
			(bool AContaIntacta, bool ACopiaIntacta, bool AContaCalada) ComACopiaVelha(Action gravador)
			{
				File.WriteAllBytes(Caminho(LgnQuebra), boa);
				File.WriteAllBytes(Caminho(LgnGemea), aCopiaVelha);
				gravador();
				return (Intacta(LgnQuebra, boa), Intacta(LgnGemea, aCopiaVelha), loja.Carregar(LgnQuebra) is { Calada: true });
			}
			// (a revisao do pedido 251) A BANCADA NAO RODA GRAVADOR NENHUM NUMA PASTA QUE TENHA COPIA SAUDAVEL DE MAIS ALGUEM: com o defeito
			// ligado (o jogo de antes) a faxina, a reciclagem e o descalar gravam TODA copia da pasta por cima da conta dela. Nesta hora a
			// pasta nao tem copia nenhuma (a L6 tirou as dela); havendo uma, a montagem reprova e nenhuma medida roda.
			List<AccountStore.ArquivoAParte> aParteAntesDaL7 = [];
			loja.Todas(out _, aParteAntesDaL7);
			bool pastaSemCopiaAlheia = !aParteAntesDaL7.Any(fora => fora.Conta.Length > 0);
			AfirmarLgn("(montagem L7) ha uma copia VELHA da conta da prova (calada, com um conhecido de uma vaga vazia que a conta de verdade nao tem), a conta de verdade nao esta calada, ninguem esta nela, e a pasta nao tem copia saudavel de mais ninguem (com uma, a bancada nao roda os gravadores)",
				pastaSemCopiaAlheia && aCopiaVelha.Length > 0 && !aCopiaVelha.AsSpan().SequenceEqual(boa) && Encoding.UTF8.GetString(aCopiaVelha).Contains($"\"{sigDaVagaVazia}\"")
				&& !Encoding.UTF8.GetString(boa).Contains(sigDaVagaVazia) && loja.Carregar(LgnQuebra) is { Calada: false }
				&& loja.Carregar(LgnVizinha) is { } aVizinhaDaL7 && aVizinhaDaL7.Slots[2] == null && CopiasVivas(LgnQuebra) == 0,
				$"a copia: {aCopiaVelha.Length} bytes; a conta: {boa.Length}");

			var naReciclagem = pastaSemCopiaAlheia ? ComACopiaVelha(() => EsquecerAAssinaturaNoConvivio(sigDaVagaVazia)) : default;
			var naFaxina = pastaSemCopiaAlheia ? ComACopiaVelha(VarrerOConvivioDeQuemNaoExisteMais) : default;
			var naReciclagemAntes = pastaSemCopiaAlheia ? SoNasListas(() => ComACopiaVelha(() => EsquecerAAssinaturaNoConvivio(sigDaVagaVazia))) : default;
			var naFaxinaAntes = pastaSemCopiaAlheia ? SoNasListas(() => ComACopiaVelha(VarrerOConvivioDeQuemNaoExisteMais)) : default;
			// ...e o TERCEIRO gravador: o "descalar todos" do painel, que grava de volta toda conta calada que le (a copia velha e calada).
			var noDescalar = pastaSemCopiaAlheia && adm != null ? ComACopiaVelha(() => AdminDescalarTodos(adm)) : default;
			var noDescalarAntes = pastaSemCopiaAlheia && adm != null ? SoNasListas(() => ComACopiaVelha(() => AdminDescalarTodos(adm))) : default;
			AfirmarLgn("L7a. a RECICLAGEM DE VAGA (a assinatura que a copia velha cita e esquecida) NAO grava a copia por cima da conta: o arquivo da conta de verdade fica byte a byte como estava, e a copia tambem -- ela nao e lida como conta",
				naReciclagem.AContaIntacta && naReciclagem.ACopiaIntacta && !naReciclagem.AContaCalada,
				$"a conta intacta: {naReciclagem.AContaIntacta}; a copia intacta: {naReciclagem.ACopiaIntacta}; a conta ficou calada: {naReciclagem.AContaCalada}");
			AfirmarLgn("L7b. a FAXINA DA SUBIDA (que tira de cada conta a ficha de quem nao existe mais) tambem nao: a conta e a copia ficam byte a byte como estavam",
				naFaxina.AContaIntacta && naFaxina.ACopiaIntacta && !naFaxina.AContaCalada,
				$"a conta intacta: {naFaxina.AContaIntacta}; a copia intacta: {naFaxina.ACopiaIntacta}; a conta ficou calada: {naFaxina.AContaCalada}");
			AfirmarLgn("L7c. CONTRA-EXEMPLO (defeito injetado: a copia so sai das listas, o jogo de antes): a reciclagem e a faxina leem a copia como a conta e a GRAVAM no arquivo da conta de verdade -- ele deixa de ser o que era e passa a trazer a marca da copia velha (calada) -- a regua REPROVA",
				!naReciclagemAntes.AContaIntacta && naReciclagemAntes.AContaCalada && !naFaxinaAntes.AContaIntacta && naFaxinaAntes.AContaCalada,
				$"na reciclagem: a conta intacta {naReciclagemAntes.AContaIntacta}, calada {naReciclagemAntes.AContaCalada}; na faxina: intacta {naFaxinaAntes.AContaIntacta}, calada {naFaxinaAntes.AContaCalada}");
			AfirmarLgn("L7f. o DESCALAR TODOS do painel (que grava de volta toda conta calada que le) tambem nao: a copia calada nao e lida como conta, e a conta e a copia ficam byte a byte como estavam",
				noDescalar.AContaIntacta && noDescalar.ACopiaIntacta,
				$"a conta intacta: {noDescalar.AContaIntacta}; a copia intacta: {noDescalar.ACopiaIntacta}");
			AfirmarLgn("L7g. CONTRA-EXEMPLO (o mesmo defeito): o descalar todos descala a copia e a GRAVA no arquivo da conta de verdade -- a regua REPROVA",
				!noDescalarAntes.AContaIntacta && noDescalarAntes.ACopiaIntacta,
				$"a conta intacta: {noDescalarAntes.AContaIntacta}; a copia intacta: {noDescalarAntes.ACopiaIntacta}");

			// A BUSCA POR NOME DE PERSONAGEM dos comandos de admin, com a copia na pasta: o personagem "Quebrado" e de UMA conta.
			File.WriteAllBytes(Caminho(LgnQuebra), boa);
			File.WriteAllBytes(Caminho(LgnGemea), aCopiaVelha);
			AccountSave? achadaPeloPersonagem = loja.Achar("Quebrado", out List<string> empateDaBusca, out _);
			List<string> empateDaBuscaAntes = [];
			AccountSave? achadaPeloPersonagemAntes = SoNasListas(() => loja.Achar("Quebrado", out empateDaBuscaAntes, out _));
			File.Delete(Caminho(LgnGemea));
			AfirmarLgn("L7d. a BUSCA POR NOME DE PERSONAGEM dos comandos de admin acha a conta UMA vez, sem empate, com a copia na pasta",
				achadaPeloPersonagem is { Conta: LgnQuebra, Calada: false } && empateDaBusca.Count == 0,
				$"achou: {achadaPeloPersonagem?.Conta ?? "(nada)"}; empate: {empateDaBusca.Count}");
			AfirmarLgn("L7e. CONTRA-EXEMPLO (o mesmo defeito): a busca acha a conta DUAS vezes e recusa por empate -- a regua REPROVA",
				achadaPeloPersonagemAntes == null && empateDaBuscaAntes.SequenceEqual([LgnQuebra, LgnQuebra]),
				$"achou: {achadaPeloPersonagemAntes?.Conta ?? "(nada)"}; empate: {string.Join(", ", empateDaBuscaAntes)}");

			// ============================================================ L8) o comando de admin diante da conta que so esta numa COPIA
			GD.Print("[login] -- L8) o comando de admin diz quando a conta que procurou esta numa copia: o arquivo dela foi renomeado (2026-11-25, o pedido 252) --");
			// O ARQUIVO DA CONTA DA PROVA "RENOMEADO": ele sai da pasta e fica so a copia, de nome que uma conta abre (`bancada_login_gemea`),
			// com a conta da prova dentro e um personagem que SO a copia tem ("Quebradx": o da conta de verdade e o "Quebrado"). Feita pela
			// propria loja, como a copia velha da L7: gravada no arquivo da conta e lida de la.
			const string haCopia = "NA PASTA DE SAVES HA UMA COPIA: ", personagemDaCopia = "Quebradx", comOArquivoDeVolta = "Com o arquivo renomeado, ligue o servidor de novo com a flag.";
			byte[] aCopiaDaL8 = [];
			if (loja.Carregar(LgnQuebra) is { } paraACopia && paraACopia.Slots[0] is { } personagemParaACopia)
			{
				personagemParaACopia.Nome = personagemDaCopia;
				loja.Gravar(paraACopia);
				aCopiaDaL8 = File.ReadAllBytes(Caminho(LgnQuebra));
			}
			string NaoAcheiO(string digitado) => $"nao achei conta nem personagem chamado '{digitado}'.";
			string FimLivre(string conta) => $", e o arquivo dessa conta ({conta}.json) NAO esta na pasta. Renomeado pra {conta}.json ele volta a ser a conta;"
											 + " ate la, entrar com o nome dela cria uma conta NOVA, vazia.";
			string FimEmUso(string conta) => $", e o arquivo dessa conta ({conta}.json) NAO esta na pasta. A conta esta EM USO agora: a proxima gravacao dela recria o {conta}.json.";
			string FraseDe(string arquivo) => $"{haCopia}o arquivo {arquivo}.json traz dentro a conta '{LgnQuebra}'{FimLivre(LgnQuebra)}";
			string fraseDaConta = FraseDe(LgnGemea);
			string fraseDoPersonagem = $"{haCopia}o arquivo {LgnGemea}.json traz dentro a conta '{LgnQuebra}', que tem um personagem chamado '{personagemDaCopia}'{FimLivre(LgnQuebra)}";
			string aDaVizinha = $"a conta '{LgnVizinha}' nao e administradora.";
			string TambemNaCopia(string digitado, int quantas, string donas) => $"'{digitado}' e o nome de personagem de {quantas} conta(s) ({donas}), e a pasta de saves tem uma copia que tambem traz esse nome -- nada foi feito: use o nome da CONTA do personagem.";
			string asDuasDonas = string.Join(", ", new[] { LgnGravada, LgnVizinha }.OrderBy(n => n, StringComparer.OrdinalIgnoreCase));
			// SO A COPIA NA PASTA, e nada mais mexido: o arquivo da conta nao volta (nenhum comando o recria) e a copia fica como esta.
			void SoACopiaNaPasta()
			{
				File.Delete(Caminho(LgnQuebra));
				File.WriteAllBytes(Caminho(LgnGemea), aCopiaDaL8);
			}
			bool NadaMexido() => !File.Exists(Caminho(LgnQuebra)) && Intacta(LgnGemea, aCopiaDaL8);
			bool SoONaoAcheiEAFrase(List<string> falas, string digitado, string frase) => falas.Count == 2 && falas[0] == NaoAcheiO(digitado) && falas[1] == frase;
			static string Copias(List<AccountStore.CopiaSemAConta> l) =>
				l.Count == 0 ? "(nenhuma)" : string.Join(" | ", l.Select(c => $"{c.Arquivo}.json -> a conta '{c.Conta}', o personagem '{c.Personagem}'"));
			// O PRIMEIRO PERSONAGEM DE UMA CONTA ganha outro nome NO DISCO, pela loja. A conta vizinha traz, desde a L3o, um personagem com o
			// NOME da conta da prova (o homonimo) -- o palco das reguas do nome que casa com a copia E com outra conta. As duas contas
			// mexidas voltam ao que eram (byte a byte) antes de a familia seguir.
			bool OPersonagemSeChama(string conta, string nome)
			{
				if (loja.Carregar(conta) is not { } aMexida || aMexida.Slots[0] is not { } oPersonagemDela) return false;
				oPersonagemDela.Nome = nome;
				loja.Gravar(aMexida);
				return true;
			}
			// O MESMO COMANDO com o defeito ligado: a copia perde pro personagem (o jogo do pedido 251).
			List<string> NoJogoDo251(string linha)
			{
				AccountStore.CopiaPerdeProPersonagemDeTeste = true;
				try { return NoTerminal(linha); }
				finally { AccountStore.CopiaPerdeProPersonagemDeTeste = false; }
			}

			byte[] aVizinhaComOHomonimo = File.ReadAllBytes(Caminho(LgnVizinha)), aGravadaNoDisco = File.ReadAllBytes(Caminho(LgnGravada));
			bool haOHomonimo = loja.Carregar(LgnVizinha) is { } aVizinhaNoComeco && aVizinhaNoComeco.Slots[0] is { Nome: LgnQuebra };
			SoACopiaNaPasta();
			// (1) O HOMONIMO: o nome digitado e o da CONTA que so esta na copia E o de um personagem da vizinha.
			List<string> comOHomonimo = NoTerminal($"desadmin {LgnQuebra}"), comOHomonimoAntes = NoJogoDo251($"desadmin {LgnQuebra}");
			bool aVizinhaIntacta = Intacta(LgnVizinha, aVizinhaComOHomonimo);
			// (2) O MESMO PERSONAGEM NA COPIA E NUMA CONTA DE VERDADE (antes do pedido 251 a varredura lia a copia: era empate).
			bool aVizinhaTemOPersonagemDaCopia = OPersonagemSeChama(LgnVizinha, personagemDaCopia);
			List<string> peloPersonagemDosDois = NoTerminal($"desadmin {personagemDaCopia}"), peloPersonagemDosDoisAntes = NoJogoDo251($"desadmin {personagemDaCopia}");
			// (3) ...E EM DUAS CONTAS DE VERDADE: com a copia, e -- o arquivo da conta de volta na pasta -- sem ela (o empate de sempre).
			bool aGravadaTemOPersonagemDaCopia = OPersonagemSeChama(LgnGravada, personagemDaCopia);
			List<string> deDuasContasComACopia = NoTerminal($"desadmin {personagemDaCopia}");
			File.WriteAllBytes(Caminho(LgnQuebra), boa);
			List<string> deDuasContasSemACopia = NoTerminal($"desadmin {personagemDaCopia}");
			SoACopiaNaPasta();
			File.WriteAllBytes(Caminho(LgnGravada), aGravadaNoDisco);
			// (4) PRAS OUTRAS REGUAS, conta nenhuma de verdade tem o nome da conta da prova nem o do personagem da copia.
			bool semOHomonimo = OPersonagemSeChama(LgnVizinha, "Vizinho");
			AfirmarLgn("(montagem L8) o arquivo da conta da prova saiu da pasta e ficou so a copia dela, de outro nome, com um personagem que so a copia tem; a vizinha trazia o homonimo e o personagem dela mudou de nome (conta nenhuma da pasta tem o nome da conta da prova nem o do personagem da copia), e o jogador do painel esta no mundo",
				haOHomonimo && aVizinhaTemOPersonagemDaCopia && aGravadaTemOPersonagemDaCopia && semOHomonimo && aCopiaDaL8.Length > 0 && adm != null
				&& loja.Carregar(LgnQuebra) == null && loja.Achar(LgnQuebra) == null && loja.Achar(personagemDaCopia) == null
				&& loja.Abrir(LgnGemea, out AccountSave? naGemea, out _) == AccountStore.Leitura.Lida && naGemea is { Conta: LgnQuebra } && naGemea.Slots[0]?.Nome == personagemDaCopia
				&& Intacta(LgnGravada, aGravadaNoDisco) && NadaMexido(),
				$"o homonimo: {haOHomonimo}; a copia: {aCopiaDaL8.Length} bytes; o arquivo da conta ainda esta la: {File.Exists(Caminho(LgnQuebra))}");

			AfirmarLgn("L8o. O COMANDO NAO ESCOLHE ENTRE A COPIA E OUTRA CONTA: com o nome da conta que so esta numa copia sendo tambem o de um personagem de OUTRA conta, ele nao cai nela -- diz de quem e o personagem e que ha uma copia com esse nome, diz a copia, e nada e feito",
				comOHomonimo.SequenceEqual([TambemNaCopia(LgnQuebra, 1, LgnVizinha), fraseDaConta]) && aVizinhaIntacta, Falas(comOHomonimo));
			AfirmarLgn("L8oa. CONTRA-EXEMPLO (defeito injetado: a copia perde pro personagem, o jogo do pedido 251): o comando cai CALADO na outra conta, a dona do personagem -- a regua REPROVA",
				comOHomonimoAntes.SequenceEqual([aDaVizinha]), Falas(comOHomonimoAntes));
			AfirmarLgn("L8t. ...e o mesmo quando o que casa e um PERSONAGEM da copia: o personagem que a copia e UMA conta de verdade tem nao resolve pra conta de verdade (antes do pedido 251 era empate) -- a fala das duas coisas, e a frase da copia com o personagem",
				peloPersonagemDosDois.SequenceEqual([TambemNaCopia(personagemDaCopia, 1, LgnVizinha), fraseDoPersonagem]), Falas(peloPersonagemDosDois));
			AfirmarLgn("L8ta. CONTRA-EXEMPLO (o mesmo defeito): o comando cai calado na conta de verdade -- a regua REPROVA",
				peloPersonagemDosDoisAntes.SequenceEqual([aDaVizinha]), Falas(peloPersonagemDosDoisAntes));
			AfirmarLgn("L8v. com o personagem em DUAS contas de verdade e na copia, a fala conta as duas donas e diz a copia",
				deDuasContasComACopia.SequenceEqual([TambemNaCopia(personagemDaCopia, 2, asDuasDonas), fraseDoPersonagem]), Falas(deDuasContasComACopia));
			AfirmarLgn("L8u. (guarda) com o arquivo da conta DE VOLTA na pasta a copia nao conta: o personagem de duas contas de verdade da o empate de sempre, sem falar de copia",
				deDuasContasSemACopia.SequenceEqual([$"'{personagemDaCopia}' e o nome de personagem de 2 contas ({asDuasDonas}) -- use o nome da CONTA."]), Falas(deDuasContasSemACopia));

			List<string> doAdminL8 = NoTerminal($"admin {LgnQuebraGrafia}");
			AfirmarLgn("L8a. no TERMINAL, o `admin` na conta que so esta numa COPIA (por outra grafia do nome) diz, depois do \"nao achei\", o arquivo que a traz dentro, que o arquivo dela NAO esta na pasta e com que nome ele volta a ser a conta",
				doAdminL8.Count >= 2 && doAdminL8[0] == NaoAcheiO(LgnQuebraGrafia) && doAdminL8[1] == fraseDaConta, Falas(doAdminL8));
			AfirmarLgn("L8b. ...e NAO emenda \"a conta nasce no primeiro login\": entrar com esse nome criaria uma conta nova e vazia -- sao duas falas, e nada e mexido no disco (o arquivo da conta nao renasce, a copia fica byte a byte)",
				doAdminL8.Count == 2 && !doAdminL8.Any(f => f.Contains(nasceNoLogin)) && NadaMexido(), Falas(doAdminL8));

			int certosNoTerminalL8 = 0;
			string erradosNoTerminalL8 = "";
			foreach (string cmd in outros.Append("senha"))
			{
				List<string> falas = NoTerminal(cmd == "senha" ? $"senha {LgnQuebra} senha-trocada" : $"{cmd} {LgnQuebra}");
				if (SoONaoAcheiEAFrase(falas, LgnQuebra, fraseDaConta)) certosNoTerminalL8++;
				else erradosNoTerminalL8 += $" [{cmd}: {Falas(falas)}]";
			}
			AfirmarLgn("L8c. o mesmo no `desadmin`, `banir`, `perdoar`, `calar`, `descalar` e `senha` do terminal: o \"nao achei\" e a frase da copia, e nenhum grava nada",
				certosNoTerminalL8 == outros.Length + 1 && NadaMexido(), $"{certosNoTerminalL8} de {outros.Length + 1} certos{erradosNoTerminalL8}");

			int certosNoPainelL8 = 0;
			string erradosNoPainelL8 = "";
			foreach (string verbo in verbos)
			{
				List<string> falas = NoPainel(adm, verbo, LgnQuebra);
				if (SoONaoAcheiEAFrase(falas, LgnQuebra, fraseDaConta)) certosNoPainelL8++;
				else erradosNoPainelL8 += $" [{verbo}: {Falas(falas)}]";
			}
			AfirmarLgn("L8d. no PAINEL, promover, rebaixar, banir, perdoar, a classe rara e calar na conta que so esta numa copia dizem a quem apertou o \"nao achei\" e a frase da copia, e nada e mexido",
				certosNoPainelL8 == verbos.Length && NadaMexido(), $"{certosNoPainelL8} de {verbos.Length} certos{erradosNoPainelL8}");

			List<string> peloPersonagemNoTerminal = NoTerminal($"banir {personagemDaCopia}"), peloPersonagemNoPainel = NoPainel(adm, "admin_promover", personagemDaCopia);
			AfirmarLgn("L8e. pelo nome de um PERSONAGEM que so a copia tem, o terminal e o painel dizem a mesma coisa, com o personagem na frase: a busca dos comandos e por conta OU personagem",
				SoONaoAcheiEAFrase(peloPersonagemNoTerminal, personagemDaCopia, fraseDoPersonagem) && SoONaoAcheiEAFrase(peloPersonagemNoPainel, personagemDaCopia, fraseDoPersonagem) && NadaMexido(),
				$"o terminal: {Falas(peloPersonagemNoTerminal)}; o painel: {Falas(peloPersonagemNoPainel)}");

			aindaNaoExisteAntes = UltimoAindaNaoExisteDoAdmin;
			bool flagNaCopia = PelaFlag(LgnQuebra);
			string linhaDaFlagNaCopia = ReferenceEquals(UltimoAindaNaoExisteDoAdmin, aindaNaoExisteAntes) ? "" : UltimoAindaNaoExisteDoAdmin;
			AfirmarLgn("L8f. o `--admin` na conta que so esta numa copia nao promove ninguem e escreve no log que a conta NAO TEM ARQUIVO na pasta, a frase da copia e que e pra ligar de novo com o arquivo renomeado -- sem o \"ainda nao existe\" nem o \"entre uma vez no servidor com ela\"",
				!flagNaCopia && linhaDaFlagNaCopia.Contains($"a conta '{LgnQuebra}' NAO TEM ARQUIVO na pasta de saves -- ninguem foi promovido. {fraseDaConta} {comOArquivoDeVolta}")
				&& !linhaDaFlagNaCopia.Contains("AINDA NAO EXISTE") && !linhaDaFlagNaCopia.Contains("Entre uma vez no servidor com ela") && NadaMexido(),
				linhaDaFlagNaCopia.Length > 0 ? linhaDaFlagNaCopia : "(nenhuma linha nova do --admin)");

			aindaNaoExisteAntes = UltimoAindaNaoExisteDoAdmin;
			bool flagNoPersonagem = PelaFlag(personagemDaCopia);
			string linhaDaFlagNoPersonagem = ReferenceEquals(UltimoAindaNaoExisteDoAdmin, aindaNaoExisteAntes) ? "" : UltimoAindaNaoExisteDoAdmin;
			AfirmarLgn("L8g. (guarda) o `--admin` NAO procura personagem: com o nome do personagem da copia ele escreve o \"ainda nao existe\" de sempre, sem frase de copia",
				!flagNoPersonagem && linhaDaFlagNoPersonagem.Contains("AINDA NAO EXISTE") && linhaDaFlagNoPersonagem.Contains($"'{personagemDaCopia}'") && !linhaDaFlagNoPersonagem.Contains(haCopia),
				linhaDaFlagNoPersonagem.Length > 0 ? linhaDaFlagNoPersonagem : "(nenhuma linha nova do --admin)");

			List<string> ninguemNoTerminalL8 = NoTerminal($"admin {LgnNinguem}"), ninguemNoPainelL8 = NoPainel(adm, "admin_promover", LgnNinguem);
			aindaNaoExisteAntes = UltimoAindaNaoExisteDoAdmin;
			bool flagEmNinguemL8 = PelaFlag(LgnNinguem);
			AfirmarLgn("L8h. (guarda) a conta que NAO EXISTE em arquivo nenhum continua com as respostas de sempre, com a copia de OUTRA conta na pasta: o terminal diz \"nao achei\" e \"a conta nasce no primeiro login\", o painel \"nao achei\", o `--admin` o \"ainda nao existe\"",
				ninguemNoTerminalL8.Count == 2 && ninguemNoTerminalL8[0] == NaoAcheiO(LgnNinguem) && ninguemNoTerminalL8[1].Contains(nasceNoLogin)
				&& ninguemNoPainelL8.Count == 1 && ninguemNoPainelL8[0] == NaoAcheiO(LgnNinguem) && !flagEmNinguemL8
				&& !ReferenceEquals(UltimoAindaNaoExisteDoAdmin, aindaNaoExisteAntes) && UltimoAindaNaoExisteDoAdmin.Contains("AINDA NAO EXISTE") && !UltimoAindaNaoExisteDoAdmin.Contains(haCopia)
				&& !File.Exists(Caminho(LgnNinguem)),
				$"o terminal: {Falas(ninguemNoTerminalL8)}; o painel: {Falas(ninguemNoPainelL8)}");

			// COM O ARQUIVO DA CONTA NA PASTA a conta e a dele, e a copia e so uma copia: o personagem que so a copia tem nao e achado, e
			// nao ha frase de copia (o `contas` do terminal a mostra, marcada).
			File.WriteAllBytes(Caminho(LgnQuebra), boa);
			List<string> comAContaNaPasta = NoTerminal($"desadmin {personagemDaCopia}");
			SoACopiaNaPasta();
			AfirmarLgn("L8i. (guarda) COM o arquivo da conta na pasta nao ha frase de copia: o personagem que so a copia tem nao e achado, e a resposta e so o \"nao achei\"",
				comAContaNaPasta.Count == 1 && comAContaNaPasta[0] == NaoAcheiO(personagemDaCopia), Falas(comAContaNaPasta));

			// A COPIA DE NOME RESERVADO DENTRO (como o `mundo`): esse nome nao e de conta nenhuma, e "renomeado pra ele" mandaria gravar uma
			// conta por cima de um arquivo do servidor. A bancada reserva um nome DELA; a copia e a conta da prova com esse nome dentro.
			byte[] aCopiaReservada = ondeAQuebra < 0 ? [] : [.. boa[..ondeAQuebra], .. Encoding.UTF8.GetBytes($"\"Conta\": \"{LgnReservado}\""), .. boa[(ondeAQuebra + aQuebraNoArquivo.Length)..]];
			File.WriteAllBytes(Caminho(LgnGemea), aCopiaReservada);
			List<string> antesDeReservar = NoTerminal($"desadmin {LgnReservado}");
			AccountStore.ReservarArquivo(LgnReservado + ".json");
			List<string> comONomeReservado = NoTerminal($"desadmin {LgnReservado}");
			SoACopiaNaPasta();
			AfirmarLgn("L8j. (guarda) a copia que traz dentro um nome RESERVADO nao e dita: enquanto o nome nao e reservado a frase sai, e reservado (como o `mundo`) a resposta e so o \"nao achei\"",
				aCopiaReservada.Length > 0 && antesDeReservar.Count == 2 && antesDeReservar[1].StartsWith($"{haCopia}o arquivo {LgnGemea}.json traz dentro a conta '{LgnReservado}'")
				&& AccountStore.NomeReservado(LgnReservado) && comONomeReservado.Count == 1 && comONomeReservado[0] == NaoAcheiO(LgnReservado)
				&& !File.Exists(Caminho(LgnReservado)),
				$"antes de reservar: {Falas(antesDeReservar)}; reservado: {Falas(comONomeReservado)}");

			// DUAS COPIAS da mesma conta (a de nome que uma conta abre e a de nome SOLTO): uma frase por arquivo, em ordem de nome.
			File.WriteAllBytes(caminhoDoSoltoBom, aCopiaDaL8);
			List<string> comDuasCopias = NoTerminal($"desadmin {LgnQuebra}");
			File.Delete(caminhoDoSoltoBom);
			AfirmarLgn("L8k. com DUAS copias da conta na pasta (uma de nome solto) sai uma frase por arquivo, em ordem de nome, depois do \"nao achei\"",
				comDuasCopias.SequenceEqual([NaoAcheiO(LgnQuebra), FraseDe(LgnSoltoBom), fraseDaConta]), Falas(comDuasCopias));

			// A CONTA COM ALGUEM NO MUNDO e o arquivo fora da pasta: a do jogador do painel. O login dela e recusado enquanto ele estiver la
			// (nao nasce conta nova), e a proxima gravacao regrava o arquivo, da copia viva (a L3n mediu a saida): a frase tem outro fim --
			// pelo nome digitado, e no `calar` do painel apertado NELE (a porta que acha o jogador na tela, sem passar pela busca).
			string fraseDaContaNoMundo = $"{haCopia}o arquivo {LgnGemea}.json traz dentro a conta '{LgnGravada}'{FimEmUso(LgnGravada)}";
			File.WriteAllBytes(Caminho(LgnGemea), aGravadaNoDisco);
			File.Delete(Caminho(LgnGravada));
			List<string> daContaNoMundo = NoTerminal($"desadmin {LgnGravada}"), doCalarNaTela = NoPainel(adm, "admin_calar", adm?.Name ?? "");
			bool aGravadaNaoRenasceu = !File.Exists(Caminho(LgnGravada));
			File.WriteAllBytes(Caminho(LgnGravada), aGravadaNoDisco);
			SoACopiaNaPasta();
			AfirmarLgn("L8s. a conta com alguem NO MUNDO cujo arquivo saiu da pasta: a frase diz que ela esta em uso e que a proxima gravacao dela recria o arquivo -- e nao que entrar com o nome cria uma conta nova",
				daContaNoMundo.SequenceEqual([NaoAcheiO(LgnGravada), fraseDaContaNoMundo]) && aGravadaNaoRenasceu && Corpos(LgnGravada) == 1,
				Falas(daContaNoMundo));
			AfirmarLgn("L8w. ...e o `calar` do painel apertado no jogador que esta NA TELA, com a conta dele so numa copia, diz a mesma frase depois do \"nao achei a conta desse jogador\" -- e nao cala ninguem",
				doCalarNaTela.SequenceEqual(["nao achei a conta desse jogador.", fraseDaContaNoMundo]) && aGravadaNaoRenasceu, Falas(doCalarNaTela));

			// ...E COM ALGUEM SO NA TELA DE SELECAO a frase e a da conta livre: quem sai de la nao grava nada, e o arquivo nao volta sozinho.
			bool cNaSelecao = Responde(c, LgnVizinha) && c.Slots != null;
			byte[] aVizinhaNaSelecao = File.ReadAllBytes(Caminho(LgnVizinha));
			File.WriteAllBytes(Caminho(LgnGemea), aVizinhaNaSelecao);
			File.Delete(Caminho(LgnVizinha));
			List<string> daContaNaSelecao = NoTerminal($"desadmin {LgnVizinha}");
			int vivasNaSelecao = CopiasVivas(LgnVizinha), corposNaSelecao = Corpos(LgnVizinha);
			bool cSaiu = Sai(c), aVizinhaNaoRenasceu = !File.Exists(Caminho(LgnVizinha));
			File.WriteAllBytes(Caminho(LgnVizinha), aVizinhaNaSelecao);
			SoACopiaNaPasta();
			AfirmarLgn("L8sa. a conta com alguem so na TELA DE SELECAO cujo arquivo saiu da pasta tem a frase da conta LIVRE: a saida de la nao grava nada (o arquivo nao renasce), e so renomear a copia devolve a conta",
				cNaSelecao && vivasNaSelecao == 1 && corposNaSelecao == 0 && cSaiu && aVizinhaNaoRenasceu
				&& daContaNaSelecao.SequenceEqual([NaoAcheiO(LgnVizinha), $"{haCopia}o arquivo {LgnGemea}.json traz dentro a conta '{LgnVizinha}'{FimLivre(LgnVizinha)}"]),
				$"na selecao: {cNaSelecao}, copias vivas {vivasNaSelecao}, corpos {corposNaSelecao}; o arquivo renasceu na saida: {!aVizinhaNaoRenasceu}; {Falas(daContaNaSelecao)}");

			// O JOGO DE ANTES: a busca das copias nao acha nenhuma.
			AccountStore.CopiaNaoEDitaDeTeste = true;
			List<string> doAdminAntesL8, doPainelAntesL8;
			bool flagAntesL8;
			string linhaDaFlagAntesL8;
			try
			{
				doAdminAntesL8 = NoTerminal($"admin {LgnQuebra}");
				doPainelAntesL8 = NoPainel(adm, "admin_promover", LgnQuebra);
				aindaNaoExisteAntes = UltimoAindaNaoExisteDoAdmin;
				flagAntesL8 = PelaFlag(LgnQuebra);
				linhaDaFlagAntesL8 = ReferenceEquals(UltimoAindaNaoExisteDoAdmin, aindaNaoExisteAntes) ? "" : UltimoAindaNaoExisteDoAdmin;
			}
			finally { AccountStore.CopiaNaoEDitaDeTeste = false; }
			AfirmarLgn("L8l. CONTRA-EXEMPLO (defeito injetado: a copia nao e dita, o jogo de antes): o `admin` do terminal responde \"nao achei conta nem personagem\" e manda a pessoa entrar uma vez no servidor, o painel so \"nao achei\", e o `--admin` escreve o \"AINDA NAO EXISTE ... entre uma vez no servidor com ela\" -- o caminho pra nascer uma conta vazia com o nome da que esta na copia -- a regua REPROVA",
				doAdminAntesL8.Count == 2 && doAdminAntesL8[0] == NaoAcheiO(LgnQuebra) && doAdminAntesL8[1].Contains(nasceNoLogin)
				&& doPainelAntesL8.Count == 1 && doPainelAntesL8[0] == NaoAcheiO(LgnQuebra)
				&& !flagAntesL8 && linhaDaFlagAntesL8.Contains("AINDA NAO EXISTE") && linhaDaFlagAntesL8.Contains("Entre uma vez no servidor com ela") && !linhaDaFlagAntesL8.Contains(haCopia)
				&& NadaMexido(),
				$"o terminal: {Falas(doAdminAntesL8)}; o painel: {Falas(doPainelAntesL8)}; o --admin: {linhaDaFlagAntesL8}");

			// OS NOMES QUE VEM DO DISCO (o do arquivo, e o da conta e o do personagem escritos dentro dele), na frase: cortados e sem
			// caractere de controle. A frase vai pro chat de quem apertou o painel, que acima de `Protocol.MaxFala` a recebe VAZIA.
			string comprido = new('a', 60), cortado = new string('a', 45) + "...";
			string fraseComprida = FraseDaCopiaSemAConta(new AccountStore.CopiaSemAConta(comprido, new string('c', 5000), new string('p', 5000)), noMundo: false);
			AfirmarLgn("L8m. (guarda) os nomes que vem do disco saem CORTADOS em 48 letras na frase, e ela cabe no teto do chat (`Protocol.MaxFala`) mesmo com 5000 letras em cada nome",
				fraseComprida.Contains($"o arquivo {cortado}.json traz dentro") && !fraseComprida.Contains(comprido) && fraseComprida.Length <= Jandirus.Net.Protocol.MaxFala,
				$"{fraseComprida.Length} letras (teto {Jandirus.Net.Protocol.MaxFala})");
			string fraseComControle = FraseDaCopiaSemAConta(new AccountStore.CopiaSemAConta("arquivo\r\nfalso", "conta\nfalsa", "perso\tnagem"), noMundo: false);
			AfirmarLgn("L8n. (guarda) ...e perdem o caractere de CONTROLE (o nome do arquivo so existe no disco, e a conta e o personagem sao o que esta escrito dentro dele)",
				!fraseComControle.Any(char.IsControl) && fraseComControle.Contains("o arquivo arquivo??falso.json traz dentro a conta 'conta?falsa', que tem um personagem chamado 'perso?nagem'"),
				fraseComControle.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t"));

			// NUMA PASTA A PARTE -- uma loja so da bancada, numa subpasta que a varredura da pasta de saves nao le --, o que pede arquivo de
			// nome delicado: a copia de uma conta chamada "sem nome" (o arquivo do nome VAZIO e o dela) e um arquivo SEM nome de conta que
			// traz um personagem. Feitos pela loja da caixa (a conta da prova com outro nome e outro personagem) e renomeados.
			string caixaDaL8 = Path.Combine(loja.Pasta, "_bancada_login_l8");
			List<AccountStore.CopiaSemAConta> entreEspacos = [], peloPersonagemDoSemConta = [], peloNomeVazio = [], peloSemNome = [];
			int arquivosNaCaixa = 0;
			try
			{
				if (Directory.Exists(caixaDaL8)) Directory.Delete(caixaDaL8, recursive: true);
				var caixa = new AccountStore(caixaDaL8);
				void PorNaCaixa(string conta, string personagem, string arquivo)
				{
					if (loja.Carregar(LgnGemea) is not { } molde || molde.Slots[0] is not { } oPersonagemDoMolde) return;
					molde.Conta = conta;
					oPersonagemDoMolde.Nome = personagem;
					caixa.Gravar(molde);
					File.Move(Path.Combine(caixaDaL8, AccountStore.NomeDeArquivo(conta) + ".json"), Path.Combine(caixaDaL8, arquivo + ".json"));
				}
				PorNaCaixa(LgnQuebra, "Quebrado", "copia_da_prova");
				PorNaCaixa(LgnSemNome, "Quebradz", "copia_do_sem_nome");
				PorNaCaixa("", "Quebrady", "sem_conta");
				arquivosNaCaixa = Directory.GetFiles(caixaDaL8, "*.json").Length;
				entreEspacos = caixa.CopiasSemAConta("  Quebrado  ", porPersonagem: true);
				peloPersonagemDoSemConta = caixa.CopiasSemAConta("Quebrady", porPersonagem: true);
				peloNomeVazio = caixa.CopiasSemAConta("", porPersonagem: true);
				peloSemNome = caixa.CopiasSemAConta(LgnSemNome, porPersonagem: false);
			}
			finally
			{
				if (Directory.Exists(caixaDaL8)) Directory.Delete(caixaDaL8, recursive: true);
			}
			AfirmarLgn("(montagem L8, a pasta a parte) uma loja so da bancada com tres arquivos -- a copia da conta da prova, a copia de uma conta chamada \"sem nome\" (o arquivo do nome vazio e o dela) e um arquivo sem nome de conta com um personagem --, a copia do \"sem nome\" e achada pelo nome dela, e a pasta saiu do disco",
				arquivosNaCaixa == 3 && peloSemNome.Count == 1 && peloSemNome[0] is { Arquivo: "copia_do_sem_nome", Conta: LgnSemNome, Personagem: "" } && !Directory.Exists(caixaDaL8),
				$"{arquivosNaCaixa} arquivo(s); pelo \"sem nome\": {Copias(peloSemNome)}");
			AfirmarLgn("L8p. (guarda) o nome digitado ENTRE ESPACOS casa pelo personagem do mesmo jeito: a busca das copias apara o nome, como a dos comandos",
				entreEspacos.Count == 1 && entreEspacos[0] is { Arquivo: "copia_da_prova", Conta: LgnQuebra, Personagem: "Quebrado" }, Copias(entreEspacos));
			AfirmarLgn("L8q. (guarda) o arquivo que abre SEM NOME DE CONTA nao e copia de conta nenhuma: o personagem dele nao gera frase",
				peloPersonagemDoSemConta.Count == 0, Copias(peloPersonagemDoSemConta));
			AfirmarLgn("L8r. (guarda) o nome VAZIO nao casa com copia nenhuma -- nem com a da conta \"sem nome\", cujo arquivo e o do nome vazio",
				peloNomeVazio.Count == 0, Copias(peloNomeVazio));

			File.Delete(Caminho(LgnGemea));
			File.WriteAllBytes(Caminho(LgnQuebra), boa);
			File.WriteAllBytes(Caminho(LgnVizinha), aVizinhaComOHomonimo);
			Sai(a);

			// ============================================================ L10) o limite de criacao (2026-12-11, o pedido 371)
			GD.Print("[login] -- L10) o limite de criacao: tres personagens por hora em cada conta, o admin livre (2026-12-11, o pedido 371) --");
			// ANTES DA L9, que fica por ultimo (a parada da L9j derruba todo mundo). A familia comeca e acaba com os cinco clientes fora, e
			// devolve o relogio do servidor e a prova de anfitriao como os achou (o servidor da bancada e o dedicado: prova nenhuma).
			long relogioDeAntesDaL10 = AdiantoDoRelogioDeTeste;
			byte[]? provaDeAntesDaL10 = _provaDoAnfitriao;
			try
			{
				Sai(a, b, c, q, d);
				LimiteDeCriacaoNaBancadaDeTeste = true;
				string[] contasDaL10 = [LgnLimite, LgnLimiteAdm, LgnLimiteHost, LgnLimiteNula];
				AfirmarLgn("(montagem L10) as quatro contas da familia comecam sem arquivo, e os cinco clientes da bancada estao fora",
					contasDaL10.All(contaDaFamilia => !File.Exists(Caminho(contaDaFamilia)))
					&& new[] { a, b, c, q, d }.All(cliDaFamilia => !cliDaFamilia.Conectado),
					string.Join(", ", contasDaL10.Where(contaQueSobrou => File.Exists(Caminho(contaQueSobrou)))));

				// O RELOGIO CRAVADO em minutos desde um marco: cada passo poe o relogio do servidor ali (o adianto e o do servidor inteiro,
				// como nas outras bancadas). Os passos que leem minutos caem no MEIO do minuto: a ida e volta de um pedido (milissegundos)
				// nao muda a conta dos minutos que faltam.
				long marcoDaL10 = NowMs();
				void RelogioNoMinuto(double minutos) => AdiantoDoRelogioDeTeste += marcoDaL10 + (long)(minutos * 60_000) - NowMs();
				// CRIA NA VAGA PELA PORTA (o login e a ficha do cliente cru) e, se nasceu no mundo, sai dele. Devolve se nasceu; a recusa
				// fica no `Recusa` do cliente, e a copia viva da conta na tela de selecao.
				bool CriaNaVaga(ClienteCruDeTeste quemCria, string contaQueCria, int vagaQueCria, string nomeQueNasce)
				{
					if (!Responde(quemCria, contaQueCria) || quemCria.Slots == null) return false;
					quemCria.CriarPersonagem(vagaQueCria, FichaDeClienteCru(nomeQueNasce));
					bool nasceuNaVaga = mesa.Bombeia(() => quemCria.NoMundo || quemCria.Recusa != null, 8000) && quemCria.NoMundo;
					if (nasceuNaVaga) Sai(quemCria);
					return nasceuNaVaga;
				}
				// APAGA PELA TELA DE SELECAO, digitando o nome (o `DeleteChar` de sempre). Devolve se a vaga ficou vazia.
				bool ApagaNaVaga(ClienteCruDeTeste quemApaga, string contaQueApaga, int vagaQueApaga, string nomeQueSai)
				{
					if (!Responde(quemApaga, contaQueApaga) || quemApaga.Slots == null) return false;
					quemApaga.ApagarPersonagem(vagaQueApaga, nomeQueSai);
					return mesa.Bombeia(() => quemApaga.Slots != null || quemApaga.Recusa != null, 4000)
						   && quemApaga.Slots is { } vagasQueFicaram && !vagasQueFicaram[vagaQueApaga].Ocupado;
				}
				// A COPIA VIVA da conta na tela de selecao (nula fora dela), e os instantes que o ARQUIVO dela guarda, em minutos do marco --
				// cada um no meio minuto do passo que o gravou
				AccountSave? CopiaVivaDe(string contaViva) =>
					_logados.Values.FirstOrDefault(viva => string.Equals(viva.Conta, contaViva, StringComparison.OrdinalIgnoreCase));
				List<double> InstantesNoDisco(string contaNoDisco) =>
					[.. (loja.Carregar(contaNoDisco)?.CriacoesRecentes ?? []).Order().Select(instante => (instante - marcoDaL10) / 60_000.0)];
				static bool NosPassos(List<double> gravados, params double[] passos) =>
					gravados.Count == passos.Length && gravados.Zip(passos).All(par => par.First >= par.Second && par.First < par.Second + 0.5);
				static string EmMinutos(List<double> gravadosEmMinutos) => gravadosEmMinutos.Count == 0 ? "(nenhum)"
					: string.Join(", ", gravadosEmMinutos.Select(minuto => minuto.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)));
				static string RecusaDe(ClienteCruDeTeste quemOuviu) => quemOuviu.Recusa ?? "(nada)";

				// ---- L10a) tres criacoes em vinte minutos: as tres entram, e o instante de cada uma vai pro arquivo da conta
				RelogioNoMinuto(0);
				bool criouAos0 = CriaNaVaga(b, LgnLimite, 0, "Limiteum");
				RelogioNoMinuto(10);
				bool criouAos10 = CriaNaVaga(b, LgnLimite, 1, "Limitedois");
				RelogioNoMinuto(20);
				bool criouAos20 = CriaNaVaga(b, LgnLimite, 2, "Limitetres");
				List<double> dasTres = InstantesNoDisco(LgnLimite);
				AfirmarLgn("L10a. **TRES CRIACOES NA MESMA HORA ENTRAM**: aos 0, 10 e 20 minutos do marco, uma em cada vaga -- e o instante de "
						   + "cada uma vai pro arquivo da conta",
					criouAos0 && criouAos10 && criouAos20 && NosPassos(dasTres, 0, 10, 20),
					$"entraram {criouAos0}/{criouAos10}/{criouAos20}; no arquivo, em minutos do marco: {EmMinutos(dasTres)}");

				// ---- L10b, L10c e L10d) a quarta, com uma vaga apagada e a garantia de classe rara do admin na conta
				RelogioNoMinuto(20.5);
				bool apagouAVaga1 = ApagaNaVaga(b, LgnLimite, 0, "Limiteum");
				// a garantia pela funcao do verbo `admin_classe_rara` (o arquivo e as copias vivas). O cliente cru nasce Human, e o Human tem
				// classe rara: nascido, ele a gastaria -- e o gasto fica so na memoria ate o gravar da criacao, entao a regua le a copia viva.
				if (loja.Carregar(LgnLimite) is { } paraAGarantia) MarcarClasseRara(paraAGarantia, true);
				bool quartaEntrou = CriaNaVaga(b, LgnLimite, 0, "Limitequatro");
				string? recusaDaQuarta = b.Recusa;
				AccountSave? vivaNaRecusa = CopiaVivaDe(LgnLimite), noDiscoNaRecusa = loja.Carregar(LgnLimite);
				List<double> naRecusa = InstantesNoDisco(LgnLimite);
				string fraseDos40 = string.Format(FraseDoLimiteDeCriacao, CriacoesPorJanela, 40);
				AfirmarLgn("L10b. **A QUARTA CRIACAO DA HORA E RECUSADA**: apagado o personagem da vaga 1 aos 20,5 minutos, a criacao nela ouve a "
						   + "frase do limite com os 40 minutos que faltam (a mais velha sai da janela aos 60) -- ninguem nasce, a vaga fica vazia "
						   + "na copia viva e no arquivo, e o arquivo guarda os mesmos tres instantes",
					apagouAVaga1 && !quartaEntrou && recusaDaQuarta == fraseDos40
					&& vivaNaRecusa != null && vivaNaRecusa.Slots[0] == null && noDiscoNaRecusa != null && noDiscoNaRecusa.Slots[0] == null
					&& NosPassos(naRecusa, 0, 10, 20),
					$"apagou {apagouAVaga1}; entrou {quartaEntrou}; ouviu {RecusaDe(b)}; copia viva {vivaNaRecusa != null}; no arquivo: {EmMinutos(naRecusa)}");
				AfirmarLgn("L10c. **A RECUSA NAO GASTA NADA**: a garantia de classe rara do admin continua na copia viva da tela de selecao e no "
						   + "arquivo da conta",
					vivaNaRecusa != null && vivaNaRecusa.ProximaClasseRara && noDiscoNaRecusa != null && noDiscoNaRecusa.ProximaClasseRara,
					$"copia viva {vivaNaRecusa?.ProximaClasseRara}; arquivo {noDiscoNaRecusa?.ProximaClasseRara}");
				var inglesDaL10 = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
				string quartaEmIngles = recusaDaQuarta == null ? "(nada)" : inglesDaL10.Traduzir(recusaDaQuarta);
				AfirmarLgn("L10d. **A RECUSA TEM INGLES** no `lingua-en.json`: a frase que o cliente recebeu sai inteira em ingles, com os numeros no "
						   + "lugar (o tradutor do Core, o mesmo da tela do cliente)",
					quartaEmIngles == "you already created 3 characters in the last hour: wait 40 min to create another one.", quartaEmIngles);

				// ---- L10e) passada a hora da mais velha, a criacao entra -- e a mais velha sai do arquivo
				RelogioNoMinuto(61);
				bool criouAos61 = CriaNaVaga(b, LgnLimite, 0, "Limitequatro");
				List<double> aos61 = InstantesNoDisco(LgnLimite);
				AfirmarLgn("L10e. **PASSADA A HORA DA MAIS VELHA, A CRIACAO ENTRA**: aos 61 minutos a criacao recusada aos 20,5 entra na vaga 1, e o "
						   + "arquivo fica so com os instantes da janela (10, 20 e 61: o de 0 saiu)",
					criouAos61 && NosPassos(aos61, 10, 20, 61), $"entrou {criouAos61} (ouviu {RecusaDe(b)}); no arquivo: {EmMinutos(aos61)}");

				// ---- L10f) a janela e corrida: a seguinte espera a segunda mais velha sair
				RelogioNoMinuto(61.5);
				bool apagouDeNovo = ApagaNaVaga(b, LgnLimite, 0, "Limitequatro");
				bool criouAos61e5 = CriaNaVaga(b, LgnLimite, 0, "Limitecinco");
				string fraseDos9 = string.Format(FraseDoLimiteDeCriacao, CriacoesPorJanela, 9);
				AfirmarLgn("L10f. **A JANELA E CORRIDA**: aos 61,5 minutos, apagada a vaga 1 de novo, a criacao seguinte ouve os 9 minutos que "
						   + "faltam pra de 10 sair -- a hora nao zera de uma vez",
					apagouDeNovo && !criouAos61e5 && b.Recusa == fraseDos9, $"apagou {apagouDeNovo}; entrou {criouAos61e5}; ouviu {RecusaDe(b)}");

				// ---- L10g) a conta marcada administradora pelo `admin` do terminal cria quatro seguidas -- e as quatro vao pro arquivo
				bool admNaSelecao = Responde(c, LgnLimiteAdm) && c.Slots != null;
				List<string> promoveuNaL10 = NoTerminal($"admin {LgnLimiteAdm}");
				AfirmarLgn("(montagem L10g) a conta nova, na tela de selecao, virou administradora pelo `admin` do terminal -- no arquivo e na "
						   + "copia viva",
					admNaSelecao && loja.Carregar(LgnLimiteAdm) is { Admin: true } && CopiaVivaDe(LgnLimiteAdm) is { Admin: true },
					Falas(promoveuNaL10));
				bool[] quatroDoAdmin = [CriaNaVaga(c, LgnLimiteAdm, 0, "Admum"), CriaNaVaga(c, LgnLimiteAdm, 1, "Admdois"),
										CriaNaVaga(c, LgnLimiteAdm, 2, "Admtres"), ApagaNaVaga(c, LgnLimiteAdm, 0, "Admum"),
										CriaNaVaga(c, LgnLimiteAdm, 0, "Admquatro")];
				List<double> doAdminNoDisco = InstantesNoDisco(LgnLimiteAdm);
				AfirmarLgn("L10g. **O ADMIN NAO TEM LIMITE**: a conta administradora cria quatro personagens seguidos, apagando um no meio -- e as "
						   + "quatro criacoes vao pro arquivo dela, como as de qualquer conta",
					quatroDoAdmin.All(foi => foi) && doAdminNoDisco.Count == 4,
					$"{string.Join('/', quatroDoAdmin)}; a ultima ouviu {RecusaDe(c)}; no arquivo: {EmMinutos(doAdminNoDisco)}");

				// ---- L10h) quem hospeda -- a prova de anfitriao no aperto de mao, a do cliente do "Hospedar partida" -- cria quatro seguidas
				bool hospedou = SubirComAnfitriao(porta);   // o servidor ja esta no ar: so a prova desta hospedagem nasce
				d.ProvaAoDiscar = () => ProvaDoAnfitriaoPara("127.0.0.1", porta);
				bool hostNaSelecao = Responde(d, LgnLimiteHost) && d.Slots != null;
				bool provou = mesa.ParDe(d) is { } parDoAnfitriao && EhHost(parDoAnfitriao);
				AfirmarLgn("(montagem L10h) o servidor guarda a prova de quem hospeda, o cliente a mandou no aperto de mao (e o anfitriao) e a "
						   + "conta dele NAO e administradora",
					hospedou && hostNaSelecao && provou && loja.Carregar(LgnLimiteHost) is { Admin: false },
					$"hospedou {hospedou}; na selecao {hostNaSelecao}; anfitriao {provou}");
				bool[] quatroDoAnfitriao = [CriaNaVaga(d, LgnLimiteHost, 0, "Hostum"), CriaNaVaga(d, LgnLimiteHost, 1, "Hostdois"),
											CriaNaVaga(d, LgnLimiteHost, 2, "Hosttres"), ApagaNaVaga(d, LgnLimiteHost, 0, "Hostum"),
											CriaNaVaga(d, LgnLimiteHost, 0, "Hostquatro")];
				List<double> doAnfitriaoNoDisco = InstantesNoDisco(LgnLimiteHost);
				AfirmarLgn("L10h. **QUEM HOSPEDA NAO TEM LIMITE**: o anfitriao, numa conta que nao e administradora, cria quatro personagens "
						   + "seguidos, apagando um no meio -- e as quatro vao pro arquivo dela",
					quatroDoAnfitriao.All(foi => foi) && doAnfitriaoNoDisco.Count == 4,
					$"{string.Join('/', quatroDoAnfitriao)}; a ultima ouviu {RecusaDe(d)}; no arquivo: {EmMinutos(doAnfitriaoNoDisco)}");
				Sai(d);

				// ---- L10i e L10j) o portao do processo, nas duas pontas
				bool jogoComAChave = LimiteDeCriacaoValeNesteProcesso(processoDeBancada: false);
				LimiteDeCriacaoNaBancadaDeTeste = false;
				bool jogoSemAChave = LimiteDeCriacaoValeNesteProcesso(processoDeBancada: false);
				bool bancadaSemAChave = LimiteDeCriacaoValeNesteProcesso(processoDeBancada: true);
				AfirmarLgn("L10i. **NO JOGO DE VERDADE O LIMITE VALE SEM CHAVE NENHUMA** (o servidor da VPS, o DBJ.exe, o Hospedar partida); num "
						   + "processo de bancada ou de robo, so com a chave da familia",
					ProcessoDeBancada.Value && jogoComAChave && jogoSemAChave && !bancadaSemAChave,
					$"processo de bancada {ProcessoDeBancada.Value}; jogo com a chave {jogoComAChave}, sem {jogoSemAChave}; bancada sem {bancadaSemAChave}");
				RelogioNoMinuto(62);
				bool apagouAVaga2 = ApagaNaVaga(b, LgnLimite, 1, "Limitedois");
				bool criouSemAChave = CriaNaVaga(b, LgnLimite, 1, "Limiteseis");
				AfirmarLgn("L10j. (a guarda das vizinhas) **NUMA BANCADA SEM A CHAVE A CRIACAO NAO TEM LIMITE**: a conta com tres criacoes na "
						   + "janela apaga a vaga 2 aos 62 minutos e cria nela -- as bancadas e os robos que ja existiam criam e apagam pelo fio a "
						   + "vontade",
					apagouAVaga2 && criouSemAChave,
					$"apagou {apagouAVaga2}; entrou {criouSemAChave} (ouviu {RecusaDe(b)}); no arquivo: {EmMinutos(InstantesNoDisco(LgnLimite))}");
				LimiteDeCriacaoNaBancadaDeTeste = true;

				// ---- L10k) quatro criacoes na janela (a de 62 entrou sem a chave, como entra a do admin que deixa de ser admin): a espera e
				// ate sobrarem duas. Os minutos que se leem caem a um quarto de minuto de qualquer instante gravado: a conta nunca fica na beira.
				RelogioNoMinuto(62.75);
				bool apagouAVaga3 = ApagaNaVaga(b, LgnLimite, 2, "Limitetres");
				bool criouComQuatro = CriaNaVaga(b, LgnLimite, 2, "Limitesete");
				string fraseDos18 = string.Format(FraseDoLimiteDeCriacao, CriacoesPorJanela, 18);
				AfirmarLgn("L10k. **COM QUATRO CRIACOES NA JANELA, A ESPERA E ATE SOBRAREM DUAS**: com as de 10, 20, 61 e 62 minutos no arquivo, "
						   + "aos 62,75 a criacao na vaga 3 ouve os 18 minutos que faltam pra de 20 sair -- e nao os 8 da de 10",
					apagouAVaga3 && !criouComQuatro && b.Recusa == fraseDos18,
					$"apagou {apagouAVaga3}; entrou {criouComQuatro}; ouviu {RecusaDe(b)}; no arquivo: {EmMinutos(InstantesNoDisco(LgnLimite))}");

				// ---- L10l e L10m) o arquivo de conta mexido a mao (a lista nula) e o de antes deste pedido (sem o campo)
				bool nulaNasceu = Responde(q, LgnLimiteNula) && q.Slots != null && Sai(q);
				void CampoDaLista(bool tirar)
				{
					var noArquivo = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Caminho(LgnLimiteNula)))!.AsObject();
					if (tirar) noArquivo.Remove("CriacoesRecentes");
					else noArquivo["CriacoesRecentes"] = null;
					File.WriteAllText(Caminho(LgnLimiteNula), noArquivo.ToJsonString());
				}
				if (nulaNasceu) CampoDaLista(tirar: false);
				bool comANula = nulaNasceu && File.ReadAllText(Caminho(LgnLimiteNula)).Contains("\"CriacoesRecentes\":null");
				AfirmarLgn("(montagem L10l) a conta nasceu pelo login, e o arquivo dela foi mexido a mao: a lista das criacoes e `null`",
					comANula, $"nasceu {nulaNasceu}");
				bool criouComANula = CriaNaVaga(q, LgnLimiteNula, 0, "Nulaum");
				AfirmarLgn("L10l. **A LISTA NULA NAO ESTOURA A CRIACAO**: a conta de arquivo com `null` no lugar da lista cria normalmente (sem a "
						   + "guarda, o jogador ouviria o erro do servidor em toda criacao)",
					criouComANula, $"entrou {criouComANula}; ouviu {RecusaDe(q)}");
				if (nulaNasceu) CampoDaLista(tirar: true);
				bool criouSemOCampo = CriaNaVaga(q, LgnLimiteNula, 1, "Nuladois");
				List<double> daContaVelha = InstantesNoDisco(LgnLimiteNula);
				AfirmarLgn("L10m. **A CONTA GRAVADA ANTES DESTE PEDIDO CRIA**: o arquivo sem o campo abre com a lista vazia, a criacao entra e o "
						   + "campo volta ao arquivo so com o instante dela",
					criouSemOCampo && daContaVelha.Count == 1, $"entrou {criouSemOCampo}; ouviu {RecusaDe(q)}; no arquivo: {EmMinutos(daContaVelha)}");
				Sai(a, b, c, q, d);
			}
			finally
			{
				LimiteDeCriacaoNaBancadaDeTeste = false;
				AdiantoDoRelogioDeTeste = relogioDeAntesDaL10;
				d.ProvaAoDiscar = null;
				// o `SubirComAnfitriao` so sorteia a prova se nao havia nenhuma (`??=`): devolver e apagar a que ele sorteou
				if (provaDeAntesDaL10 == null) _provaDoAnfitriao = null;
			}

			// ============================================================ L11) a marca da classe que o admin garante (2026-12-11, o pedido 372)
			GD.Print("[login] -- L11) a classe rara que o admin garante sai marcada no arquivo da conta, criada pela porta (2026-12-11, o pedido 372) --");
			// DEPOIS DA L10 (o relogio e a chave do limite ja devolvidos) e ANTES DA L9 (a parada da L9j fica por ultimo). Uma conta NOVA, so
			// dela, e tudo pelo caminho de producao: a conta nasce no login, a garantia vem pela funcao do verbo `admin_classe_rara` (o
			// arquivo e as copias vivas), cada criacao e o `CreateChar` (o cliente cru, pela porta) e cada saida do mundo e o `Drop` de
			// sempre, que grava o corpo (`Persistir`) -- e a regua le o ARQUIVO da conta. O cliente cru nasce Human; a vaga unica do LSSJ e
			// do Corrupted Majin nao vale nesta bancada (o portao fechado), e a marca nao depende dela.
			Sai(a, b, c, q, d);
			var fichaDaMarca = FichaDeClienteCru("Marcado");
			// A CLASSE MAIS RARA DA RACA, pela funcao que a garantia usa (`Birth.ClasseMaisRara`): dada no lugar da linhagem, a classe volta
			// ela mesma se esta entre as mais raras (o `Random` de semente fixa so cumpre a assinatura)
			bool EntreAsMaisRaras(string classeDaMarca) => _racas != null && classeDaMarca.Length > 0
				&& Jandirus.Core.Races.Birth.ClasseMaisRara(_racas, fichaDaMarca.Race, classeDaMarca, new Random(0)) == classeDaMarca;
			string raraDaFicha = _racas == null ? ""
				: Jandirus.Core.Races.Birth.ClasseMaisRara(_racas, fichaDaMarca.Race, fichaDaMarca.ChosenClass, new Random(0));
			AfirmarLgn("(montagem L11) a conta da familia comeca sem arquivo, os cinco clientes da bancada estao fora, o relogio e a chave do "
					   + "limite de criacao voltaram, as racas estao no modo padrao, a vaga unica esta fechada nesta bancada, e o Human do cliente "
					   + "cru tem classe mais rara",
				!File.Exists(Caminho(LgnMarca)) && new[] { a, b, c, q, d }.All(cliDaMarca => !cliDaMarca.Conectado)
				&& AdiantoDoRelogioDeTeste == relogioDeAntesDaL10 && !LimiteDeCriacaoNaBancadaDeTeste && !ClasseRaraIgnoradaDeTeste
				&& ModoDeRacas == Jandirus.Core.Races.ModoDeRacas.Padrao && !ClasseUnicaValeNesteProcesso(ProcessoDeBancada.Value)
				&& EntreAsMaisRaras(raraDaFicha),
				$"arquivo {File.Exists(Caminho(LgnMarca))}; modo {ModoDeRacas}; a mais rara do {fichaDaMarca.Race}: {raraDaFicha}");

			// a conta NOVA nasce no login (gravada na hora) e sai; a garantia do admin vem com ninguem dentro dela (o arquivo)
			bool contaDaMarcaNasceu = Responde(b, LgnMarca) && b.Slots != null && Sai(b);
			if (contaDaMarcaNasceu && loja.Carregar(LgnMarca) is { } paraAMarca) MarcarClasseRara(paraAMarca, true);
			bool garantiaNoArquivo = loja.Carregar(LgnMarca) is { ProximaClasseRara: true, Admin: false };
			// CRIA NA VAGA PELA PORTA (o login e a ficha do cliente cru: o `CreateChar` de producao) e SAI DO MUNDO pelo `Drop` de sempre.
			// Devolve se nasceu e saiu inteiro; a recusa fica no `Recusa` do cliente.
			bool NasceESaiNaMarca(int vagaDaMarca, string nomeNaMarca)
			{
				if (!Responde(b, LgnMarca) || b.Slots == null) return false;
				b.CriarPersonagem(vagaDaMarca, FichaDeClienteCru(nomeNaMarca));
				return mesa.Bombeia(() => b.NoMundo || b.Recusa != null, 8000) && b.NoMundo && Sai(b);
			}

			// ---- L11a) com a garantia: o personagem nasce com a classe mais rara, a garantia se gasta, e o ARQUIVO guarda a marca
			bool marcadoNasceu = NasceESaiNaMarca(0, "Marcado");
			AccountSave? comOMarcado = loja.Carregar(LgnMarca);
			CharacterSave? oMarcado = comOMarcado?.Slots[0];
			AfirmarLgn("L11a. **A CLASSE QUE O ADMIN GARANTE SAI MARCADA NO ARQUIVO DA CONTA**: numa conta nova e comum (nao a administradora) "
					   + "com a garantia, o personagem criado pela porta nasce com a classe mais rara do Human e a garantia se gasta -- e, depois "
					   + "de ele sair do jogo, o arquivo da conta guarda a marca (`ClasseRaraDoAdmin`): o do admin e mais um, fora da vaga unica",
				contaDaMarcaNasceu && garantiaNoArquivo && marcadoNasceu && comOMarcado is { ProximaClasseRara: false }
				&& oMarcado is { ClasseRaraDoAdmin: true } && EntreAsMaisRaras(oMarcado.Ficha.Class),
				$"conta {contaDaMarcaNasceu}; garantia antes {garantiaNoArquivo}; nasceu {marcadoNasceu} (ouviu {b.Recusa ?? "nada"}); no arquivo: "
				+ $"garantia {comOMarcado?.ProximaClasseRara}, classe {oMarcado?.Ficha.Class ?? "(vaga vazia)"}, marca {oMarcado?.ClasseRaraDoAdmin}");

			// ---- L11b) o controle: a criacao seguinte na mesma conta, sem a garantia (ja gasta), sai sem a marca
			bool comumNasceu = NasceESaiNaMarca(1, "Comum");
			AccountSave? comOComum = loja.Carregar(LgnMarca);
			CharacterSave? oComum = comOComum?.Slots[1];
			AfirmarLgn("L11b. (o controle) **SEM A GARANTIA, SEM A MARCA**: a criacao seguinte na mesma conta, pela porta, com a garantia ja "
					   + "gasta, sai do jogo sem a marca no arquivo da conta -- a marca vem da garantia, e so dela",
				comumNasceu && comOComum is { ProximaClasseRara: false } && oComum is { ClasseRaraDoAdmin: false },
				$"nasceu {comumNasceu} (ouviu {b.Recusa ?? "nada"}); no arquivo: garantia {comOComum?.ProximaClasseRara}, classe "
				+ $"{oComum?.Ficha.Class ?? "(vaga vazia)"}, marca {oComum?.ClasseRaraDoAdmin}");
			Sai(a, b, c, q, d);

			// ============================================================ L12) o filho e o renascido do Enma fora do limite (2026-12-11, o pedido 382)
			GD.Print("[login] -- L12) o filho e o renascido do Enma ficam fora do limite de criacao, criados pela porta (2026-12-11, o pedido 382) --");
			// DEPOIS DA L11 E ANTES DA L9 (a parada da L9j fica por ultimo). Uma conta NOVA, so dela, com a chave do limite ligada so aqui
			// dentro (o `finally` a desliga) e o RELOGIO DE VERDADE: o da L10 ja voltou, os passos levam segundos e a janela e de uma hora,
			// entao nenhum instante sai dela no meio da familia. Tudo pelo caminho de producao: cada criacao e o `CreateChar` (o cliente cru,
			// pela porta), cada saida do mundo e o `Drop` de sempre, a reencarnacao e o apagar pra sempre com o eco que o `EnmaReencarnar`
			// monta, e o bebe a caminho entra na fila como a `--filhosteste` o poe -- e a regua le o ARQUIVO da conta. Cada regua compara a
			// lista da janela com a de antes do passo dela, e cada passo acha a vaga que precisa: a esvaziada pela tela de selecao, ou o
			// personagem da montagem que reencarna (o da vaga 2 na L12a, o da vaga 3 na L12d).
			int bebeDaL12 = 0;
			try
			{
				Sai(a, b, c, q, d);
				bool cincoForaNaL12 = new[] { a, b, c, q, d }.All(cliDaL12 => !cliDaL12.Conectado);
				bool semArquivoFora = !File.Exists(Caminho(LgnFora));
				bool chaveEBotaoDesligados = !LimiteDeCriacaoNaBancadaDeTeste && !EcoDaReencarnacaoIgnoradoDeTeste;
				LimiteDeCriacaoNaBancadaDeTeste = true;
				// CRIA NA VAGA PELA PORTA (o login e a ficha do cliente cru, com o bebe de quem nasce: o `CreateChar` de producao) e SAI DO
				// MUNDO pelo `Drop` de sempre. Devolve se nasceu e saiu inteiro; a recusa fica no `Recusa` do cliente.
				bool NasceForaNaVaga(int vagaFora, string nomeFora, int filhoDeFora = 0)
				{
					if (!Responde(b, LgnFora) || b.Slots == null) return false;
					var fichaFora = FichaDeClienteCru(nomeFora);
					fichaFora.FilhoDe = filhoDeFora;
					b.CriarPersonagem(vagaFora, fichaFora);
					return mesa.Bombeia(() => b.NoMundo || b.Recusa != null, 8000) && b.NoMundo && Sai(b);
				}
				// A VAGA VAZIA PELA TELA DE SELECAO: quem estiver nela sai pelo `DeleteChar` de sempre, com o nome que a lista de vagas diz.
				// Devolve se a vaga ficou vazia.
				bool EsvaziaForaAVaga(int vagaEsvaziada)
				{
					if (!Responde(b, LgnFora) || b.Slots is not { } vagasAntesFora) return false;
					if (!vagasAntesFora[vagaEsvaziada].Ocupado) return true;
					b.ApagarPersonagem(vagaEsvaziada, vagasAntesFora[vagaEsvaziada].Nome);
					return mesa.Bombeia(() => b.Slots != null || b.Recusa != null, 4000)
						   && b.Slots is { } vagasDepoisFora && !vagasDepoisFora[vagaEsvaziada].Ocupado;
				}
				// A REENCARNACAO PELO ENMA de quem esta na vaga: entra no mundo por ela (o `PickSlot`), ganha o BP da regua e sai pelo
				// apagar pra sempre com o eco que o `EnmaReencarnar` monta -- a despedida derruba o cliente. Devolve o eco, ou nulo se
				// ninguem entrou pela vaga.
				Reencarnacao? ReencarnaFora(int vagaDoEnma)
				{
					if (!Responde(b, LgnFora) || b.Slots is not { } vagasDoEnma || !vagasDoEnma[vagaDoEnma].Ocupado) return null;
					b.EscolherSlot(vagaDoEnma);
					if (!mesa.Bombeia(() => b.NoMundo || b.Recusa != null, 8000) || mesa.CorpoDe(LgnFora) is not { } corpoDoEnma) return null;
					corpoDoEnma.Ficha.BP = 1_000_000;
					var ecoDoEnma = new Reencarnacao
					{
						De = corpoDoEnma.Name, BPAntigo = corpoDoEnma.Ficha.BP, Fracao = Alem.FracaoDaReencarnacao,
						BancoAntigo = Math.Max(corpoDoEnma.Ficha.hiddenpotential, 0),
					};
					ApagarOPersonagemParaSempre(corpoDoEnma, "reencarnou pelo Enma", ecoDoEnma);
					return Sai(b) ? ecoDoEnma : null;
				}
				// A LISTA DA JANELA NO ARQUIVO DA CONTA (os instantes, no relogio de verdade)
				List<long> ListaFora() => loja.Carregar(LgnFora)?.CriacoesRecentes ?? [];
				// A FRASE DO LIMITE com quaisquer minutos: no relogio de verdade eles dependem dos segundos que os passos levaram (a conta
				// deles e da L10)
				string[] pontasDaFrase = string.Format(FraseDoLimiteDeCriacao, CriacoesPorJanela, "|").Split('|');
				bool OuviuOLimite(string? recusaOuvida) => recusaOuvida != null
					&& recusaOuvida.StartsWith(pontasDaFrase[0], StringComparison.Ordinal) && recusaOuvida.EndsWith(pontasDaFrase[1], StringComparison.Ordinal)
					&& recusaOuvida.Length > pontasDaFrase[0].Length + pontasDaFrase[1].Length
					&& recusaOuvida[pontasDaFrase[0].Length..^pontasDaFrase[1].Length].All(char.IsAsciiDigit);

				// a JANELA CHEIA: tres criacoes comuns entram, e a quarta (apagado o personagem da vaga 1) e recusada
				bool[] tresFora = [NasceForaNaVaga(0, "Foraum"), NasceForaNaVaga(1, "Foradois"), NasceForaNaVaga(2, "Foratres")];
				List<long> daMontagemFora = ListaFora();
				bool vagaDaQuartaVazia = EsvaziaForaAVaga(0);
				bool quartaForaEntrou = NasceForaNaVaga(0, "Foraquatro");
				string? recusaDaQuartaFora = b.Recusa;
				AfirmarLgn("(montagem L12) a conta da familia comeca sem arquivo, os cinco clientes da bancada estao fora, o relogio voltou, a chave "
						   + "do limite e o botao que ignora o eco estavam desligados -- e, com a chave ligada, a janela fica cheia: tres criacoes "
						   + "comuns pela porta entram e vao pro arquivo, e a quarta (apagado o personagem da vaga 1) ouve a frase do limite",
					cincoForaNaL12 && semArquivoFora && AdiantoDoRelogioDeTeste == relogioDeAntesDaL10 && chaveEBotaoDesligados
					&& tresFora.All(entrouFora => entrouFora) && daMontagemFora.Count == 3 && vagaDaQuartaVazia && !quartaForaEntrou
					&& OuviuOLimite(recusaDaQuartaFora),
					$"arquivo antes {!semArquivoFora}; entraram {string.Join('/', tresFora)}; no arquivo {daMontagemFora.Count}; vaga 1 vazia "
					+ $"{vagaDaQuartaVazia}; a quarta entrou {quartaForaEntrou} (ouviu {recusaDaQuartaFora ?? "nada"})");

				// ---- L12a) o RENASCIDO DO ENMA: o personagem da vaga 2 reencarna pelo Enma, e a criacao seguinte, na vaga que vagou, nasce
				// com o eco -- fora do limite
				Reencarnacao? ecoDaL12a = ReencarnaFora(1);
				AccountSave? comOEcoFora = loja.Carregar(LgnFora);
				List<long> antesDoRenascido = ListaFora();
				bool renascidoEntrou = NasceForaNaVaga(1, "Forarenasce");
				AccountSave? doRenascidoFora = loja.Carregar(LgnFora);
				AfirmarLgn("L12a. **O RENASCIDO DO ENMA FICA FORA DO LIMITE**: com a janela cheia, o personagem da vaga 2 reencarna pelo Enma (o eco "
						   + "vai pro arquivo da conta, e a vaga fica vazia) e a criacao seguinte pela porta, nela, ENTRA -- nasce com o eco (o BP "
						   + "de quem reencarnou), o eco se gasta, e a lista da janela no arquivo continua a mesma: nem recusado, nem uma das tres",
					ecoDaL12a != null && comOEcoFora is { Reencarnacao: not null } && comOEcoFora.Slots[1] == null && renascidoEntrou
					&& doRenascidoFora is { Reencarnacao: null } && doRenascidoFora.Slots[1] is { } renascidoFora
					&& renascidoFora.Ficha.BP >= ecoDaL12a.BPDoNovo() && ListaFora().SequenceEqual(antesDoRenascido),
					$"reencarnou {ecoDaL12a != null}; eco no arquivo {comOEcoFora?.Reencarnacao != null}; entrou {renascidoEntrou} (ouviu "
					+ $"{b.Recusa ?? "nada"}); depois: eco {doRenascidoFora?.Reencarnacao != null}, BP {doRenascidoFora?.Slots[1]?.Ficha.BP:0} (o "
					+ $"eco da {ecoDaL12a?.BPDoNovo():0}); na janela {antesDoRenascido.Count} -> {ListaFora().Count}");

				// ---- L12b) o FILHO: um bebe a caminho na fila (o gesto da `--filhosteste` e do robo `--diagfilho`), e a criacao pela porta
				// que aceita nascer dele -- fora do limite
				bool vagaDoFilhoVazia = EsvaziaForaAVaga(0);
				bebeDaL12 = PorUmBebeDeTeste("Forapai", "Foramae", "Human", "Human", 100, 100);
				List<long> antesDoFilho = ListaFora();
				bool filhoEntrou = NasceForaNaVaga(0, "Forafilho", bebeDaL12);
				CharacterSave? filhoNoArquivo = loja.Carregar(LgnFora)?.Slots[0];
				AfirmarLgn("L12b. **O FILHO FICA FORA DO LIMITE**: com a janela cheia, a criacao pela porta que aceita nascer de um bebe a caminho "
						   + "ENTRA -- nasce bebe (zero anos, com a hora de bebe pela frente), o bebe sai da fila, e a lista da janela no arquivo "
						   + "continua a mesma: nem recusado, nem uma das tres",
					vagaDoFilhoVazia && filhoEntrou && filhoNoArquivo is { Idade: 0 } && filhoNoArquivo.BebeRestanteS > 0
					&& _bebes.Bebes.All(naFilaDaL12 => naFilaDaL12.Id != bebeDaL12) && ListaFora().SequenceEqual(antesDoFilho),
					$"vaga 1 vazia {vagaDoFilhoVazia}; bebe #{bebeDaL12}; entrou {filhoEntrou} (ouviu {b.Recusa ?? "nada"}); no arquivo: "
					+ $"{filhoNoArquivo?.Nome ?? "(vaga vazia)"} de {filhoNoArquivo?.Idade} anos, bebe por {filhoNoArquivo?.BebeRestanteS:0} s; na "
					+ $"fila {_bebes.Bebes.Any(aindaNaFila => aindaNaFila.Id == bebeDaL12)}; na janela {antesDoFilho.Count} -> {ListaFora().Count}");

				// ---- L12c) o controle: a criacao comum seguinte continua recusada -- e a ficha que se diz de um filho sem bebe nenhum (o
				// `FilhoDe` negativo, que o cliente do jogo nunca manda) tambem: o que fica de fora e o filho, e nao o numero
				bool vagaDoControleVazia = EsvaziaForaAVaga(1);
				List<long> antesDoControle = ListaFora();
				bool comumForaEntrou = NasceForaNaVaga(1, "Foracinco");
				string? recusaDoComumFora = b.Recusa;
				bool falsoFilhoEntrou = NasceForaNaVaga(1, "Forafalso", -1);
				string? recusaDoFalsoFilho = b.Recusa;
				AfirmarLgn("L12c. (o controle) **A CRIACAO COMUM CONTINUA RECUSADA**: depois do renascido e do filho, apagado o personagem da vaga 2, "
						   + "a criacao comum pela porta ouve a frase do limite -- e a ficha que se diz de filho sem bebe nenhum tambem --, e a "
						   + "lista da janela no arquivo continua a mesma",
					vagaDoControleVazia && !comumForaEntrou && OuviuOLimite(recusaDoComumFora) && !falsoFilhoEntrou
					&& OuviuOLimite(recusaDoFalsoFilho) && ListaFora().SequenceEqual(antesDoControle),
					$"vaga 2 vazia {vagaDoControleVazia}; a comum entrou {comumForaEntrou} (ouviu {recusaDoComumFora ?? "nada"}); a de filho sem "
					+ $"bebe entrou {falsoFilhoEntrou} (ouviu {recusaDoFalsoFilho ?? "nada"}); na janela {antesDoControle.Count} -> {ListaFora().Count}");

				// ---- L12d) o botao de bancada que ignora o eco (`EcoDaReencarnacaoIgnoradoDeTeste`, o defeito injetado da `--v030teste`:
				// o jogo de antes da v0.3.0) nao poe o renascido no limite: o eco se gasta sem dar o BP (o botao valeu), e a criacao
				// continua fora -- o renascido e quem tem o eco na conta, e nao quem ganha o BP dele
				Reencarnacao? ecoDoBotaoFora = ReencarnaFora(2);
				List<long> antesDoBotao = ListaFora();
				EcoDaReencarnacaoIgnoradoDeTeste = true;
				bool botaoEntrou = NasceForaNaVaga(2, "Forabotao");
				EcoDaReencarnacaoIgnoradoDeTeste = false;
				AccountSave? doBotaoFora = loja.Carregar(LgnFora);
				AfirmarLgn("L12d. **O BOTAO QUE IGNORA O ECO NAO TIRA O RENASCIDO DE FORA**: o personagem da vaga 3 (o ultimo da montagem) reencarna "
						   + "pelo Enma, e com o botao de bancada que ignora o eco ligado a criacao seguinte pela porta, nela, ENTRA sem o BP do "
						   + "eco (o eco se gasta) -- e a lista da janela no arquivo continua a mesma",
					ecoDoBotaoFora != null && botaoEntrou && doBotaoFora is { Reencarnacao: null } && doBotaoFora.Slots[2] is { } doBotaoNaVaga
					&& doBotaoNaVaga.Ficha.BP < ecoDoBotaoFora.BPDoNovo() && ListaFora().SequenceEqual(antesDoBotao),
					$"reencarnou {ecoDoBotaoFora != null}; entrou {botaoEntrou} (ouviu {b.Recusa ?? "nada"}); depois: eco "
					+ $"{doBotaoFora?.Reencarnacao != null}, BP {doBotaoFora?.Slots[2]?.Ficha.BP:0} (o eco daria {ecoDoBotaoFora?.BPDoNovo():0}); "
					+ $"na janela {antesDoBotao.Count} -> {ListaFora().Count}");
				Sai(a, b, c, q, d);
			}
			finally
			{
				LimiteDeCriacaoNaBancadaDeTeste = false;
				EcoDaReencarnacaoIgnoradoDeTeste = false;
				// o bebe que a familia pos e nao nasceu (so no jogo errado) sai da fila
				if (bebeDaL12 > 0) TirarOBebeDaFilaDeTeste(bebeDaL12);
			}

			// ============================================================ L9) a porta diz quem passa
			GD.Print("[login] -- L9) a porta diz quem passa: quem entra no servidor, quem entra no jogo e com quem, quem sai (2026-12-09, os pedidos 351 e 358) --");
			// O OLHO: um jogador no mundo, o UNICO, que le as linhas da porta pelo fio (o cliente cru dele); ao lado dele um NPC, que nao le; e a
			// vizinha parada na tela de selecao, que nao tem chat. A escuta do servidor diz a quem cada linha foi ENTREGUE -- o NPC inclusive.
			List<(int Para, string Autor, string Texto)>? entregasDeAntesDaL9 = EscutaDeEntregas;
			var entreguesNaL9 = new List<(int Para, string Autor, string Texto)>();
			ServerPlayer? npcDaPorta = null;
			EscutaDeEntregas = entreguesNaL9;
			try
			{
				Sai(b, c, q, d);
				bool olhoNoMundo = Responde(a, LgnOlho) && a.Slots != null && EntraNoMundo(a, "Olho");
				ServerPlayer? quemAssiste = mesa.CorpoDe(LgnOlho);
				int idDoOlho = quemAssiste?.Id ?? -1;
				if (quemAssiste != null)
					npcDaPorta = NascerNpc("cidadao", quemAssiste.Zone, quemAssiste.Pos + new Vec2(ZoneCollision.TileSize * 3, 0), 7_957_351);
				bool cSoNaSelecao = Responde(c, LgnVizinha) && c.Slots != null && Corpos(LgnVizinha) == 0;
				AfirmarLgn("(montagem L9) o olho no mundo, o unico jogador nele, com um NPC ao lado; a vizinha so na tela de selecao",
					olhoNoMundo && quemAssiste != null && npcDaPorta != null && Jogadores.Count() == 1 && cSoNaSelecao,
					$"olho {olhoNoMundo}; NPC {npcDaPorta?.Name ?? "(nao nasceu)"}; jogadores no mundo {Jogadores.Count()}; a vizinha ouviu {Ouviu(c)}");

				// AS LINHAS DA PORTA, pelo texto que o servidor escreve (`AnunciarAPorta`)
				static bool DaPorta(string t) => t.EndsWith(" entrou no servidor.", StringComparison.Ordinal)
					|| t.EndsWith(" saiu do servidor.", StringComparison.Ordinal) || t.EndsWith(" saiu do jogo.", StringComparison.Ordinal)
					|| t.Contains(" entrou no jogo com ", StringComparison.Ordinal);
				// O MARCO: uma linha da bancada ao olho, pelo mesmo canal confiavel e ordenado das linhas da porta -- chegou o marco, chegou
				// tudo o que o servidor mandou antes dele. Devolve quantas falas o olho tem dali: o comeco da janela de um passo, sem a cauda
				// do passo de antes (a linha da vizinha, que logou na montagem; as da conta nula, que nasce pela porta na L9g).
				const string MarcoDaL9 = "(bancada) o marco da L9";
				int Marco()
				{
					int falasAntesDoMarco = a.Falas.Count;
					if (quemAssiste != null)
					{
						Avisar(quemAssiste, MarcoDaL9);
						mesa.Bombeia(() => a.Falas.Skip(falasAntesDoMarco).Any(f => f.Texto == MarcoDaL9), 4000);
					}
					return a.Falas.Count;
				}
				// O QUE O OLHO LEU DA PORTA desde a fala `desde`, ate um marco. A espera a mais e a da vizinha, que nao tem corpo pra receber
				// marco.
				List<string> LeuAte(int desde)
				{
					Marco();
					mesa.Bombeia(() => false, 100);
					return [.. a.Falas.Skip(desde).Select(f => f.Texto).Where(DaPorta)];
				}
				// AS LINHAS DA PORTA ENTREGUES desde a entrega `desde`, a quem quer que seja: exatamente estas, nesta ordem, e todas ao olho
				bool SoProOlho(int desde, params string[] linhas)
				{
					var daJanela = entreguesNaL9.Skip(desde).Where(e => DaPorta(e.Texto)).ToList();
					return daJanela.Count == linhas.Length && daJanela.All(e => e.Para == idDoOlho) && daJanela.Select(e => e.Texto).SequenceEqual(linhas);
				}
				string Entregues(int desde) => string.Join(" | ", entreguesNaL9.Skip(desde).Where(e => DaPorta(e.Texto))
					.Select(e => $"#{e.Para}{(e.Para == idDoOlho ? " (o olho)" : "")} '{e.Texto}'"));

				// ---- L9a e L9b) quem entra no servidor (a janela comeca num marco: a linha da vizinha, que logou na montagem, fica de fora)
				int lidoAntes = Marco(), entregueAntes = entreguesNaL9.Count;
				bool bLogou = Responde(b, LgnQuebraGrafia) && b.Slots != null;
				List<string> noLogin = LeuAte(lidoAntes);
				string entrouNoServidor = $"{LgnQuebra} entrou no servidor.";
				AfirmarLgn("L9a. **QUEM ENTRA NO SERVIDOR E ANUNCIADO**: o olho no mundo le '<conta> entrou no servidor.' uma vez -- com o nome que o "
						   + $"arquivo guarda, e nao a grafia digitada ({LgnQuebraGrafia})",
					bLogou && noLogin.SequenceEqual(new[] { entrouNoServidor }), $"logou {bLogou}; o olho leu {Falas(noLogin)}");
				AfirmarLgn("L9b. ...e SO quem esta no mundo a recebe: nem o NPC ao lado do olho, nem a vizinha na tela de selecao, nem quem acabou de logar",
					SoProOlho(entregueAntes, entrouNoServidor) && c.Falas.Count == 0 && b.Falas.Count == 0,
					$"entregues: {Entregues(entregueAntes)}; a vizinha leu {c.Falas.Count}, quem logou {b.Falas.Count}");

				// ---- L9c) quem entra no jogo, e com quem
				lidoAntes = Marco();
				entregueAntes = entreguesNaL9.Count;
				bool bNoMundo = bLogou && EntraNoMundo(b, null);
				List<string> naEntrada = LeuAte(lidoAntes);
				string entrouNoJogo = $"{LgnQuebra} entrou no jogo com Quebrado.";
				AfirmarLgn("L9c. **QUEM ENTRA NO JOGO E ANUNCIADO COM O PERSONAGEM**: o olho le '<conta> entrou no jogo com <personagem>.' uma vez, "
						   + "e so ele a recebe -- nem quem entrou, nem o NPC, nem a vizinha na tela de selecao",
					bNoMundo && naEntrada.SequenceEqual(new[] { entrouNoJogo }) && SoProOlho(entregueAntes, entrouNoJogo) && c.Falas.Count == 0,
					$"entrou {bNoMundo}; o olho leu {Falas(naEntrada)}; entregues: {Entregues(entregueAntes)}; a vizinha leu {c.Falas.Count}");

				// ---- L9d) quem sai do jogo
				lidoAntes = Marco();
				entregueAntes = entreguesNaL9.Count;
				bool bSaiu = bNoMundo && Sai(b);
				List<string> naSaida = LeuAte(lidoAntes);
				string saiuDoJogo = $"{LgnQuebra} (Quebrado) saiu do jogo.";
				AfirmarLgn("L9d. **QUEM SAI DO JOGO E ANUNCIADO**: o olho le '<conta> (<personagem>) saiu do jogo.' uma vez, e so ele a recebe -- nao o "
						   + "corpo que saiu, que ainda esta na lista quando a linha sai",
					bSaiu && naSaida.SequenceEqual(new[] { saiuDoJogo }) && SoProOlho(entregueAntes, saiuDoJogo),
					$"saiu {bSaiu}; o olho leu {Falas(naSaida)}; entregues: {Entregues(entregueAntes)}");

				// ---- L9e) quem sai da tela de selecao
				lidoAntes = Marco();
				entregueAntes = entreguesNaL9.Count;
				bool bSaiuDaSelecao = Responde(b, LgnQuebraGrafia) && b.Slots != null && Sai(b);
				List<string> daSelecao = LeuAte(lidoAntes);
				string saiuDoServidor = $"{LgnQuebra} saiu do servidor.";
				AfirmarLgn("L9e. **QUEM SAI DA TELA DE SELECAO E ANUNCIADO**: a conta entra no servidor e cai sem entrar no jogo -- o olho le as duas "
						   + "linhas, nesta ordem ('entrou no servidor', 'saiu do servidor'), e so ele as recebe",
					bSaiuDaSelecao && daSelecao.SequenceEqual(new[] { entrouNoServidor, saiuDoServidor })
					&& SoProOlho(entregueAntes, entrouNoServidor, saiuDoServidor),
					$"saiu {bSaiuDaSelecao}; o olho leu {Falas(daSelecao)}; entregues: {Entregues(entregueAntes)}");

				// ---- L9f) o login recusado e calado
				lidoAntes = Marco();
				entregueAntes = entreguesNaL9.Count;
				bool senhaErrada = Responde(d, LgnQuebra, "senha-errada") && d.Slots == null && d.Recusa == "senha incorreta";
				bool olhoJaDentro = Responde(d, LgnOlho) && d.Slots == null && d.Recusa == jaConectada;
				bool dSaiu = Sai(d);
				List<string> nasRecusas = LeuAte(lidoAntes);
				AfirmarLgn("L9f. **O LOGIN RECUSADO E CALADO**: a senha errada e a conta ja conectada nao viram 'entrou no servidor', e quem cai depois "
						   + "da recusa nao vira 'saiu do servidor' -- linha da porta nenhuma, pra ninguem",
					senhaErrada && olhoJaDentro && dSaiu && nasRecusas.Count == 0 && SoProOlho(entregueAntes),
					$"senha errada {senhaErrada}; conta do olho {olhoJaDentro} (ouviu {Ouviu(d)}); o olho leu {Falas(nasRecusas)}; "
					+ $"entregues: {Entregues(entregueAntes)}");

				// ---- L9g) a conta sem nome: nasce pela porta e a bancada apaga o nome de dentro do arquivo, como na L1n (as linhas do nascimento
				// ficam antes do marco da janela)
				const char Aspas = '"';
				if (File.Exists(Caminho(LgnNula))) File.Delete(Caminho(LgnNula));
				bool nulaPelaPorta = Responde(d, LgnNula) && d.Slots != null && Sai(d);
				byte[] daNulaDeNovo = nulaPelaPorta ? File.ReadAllBytes(Caminho(LgnNula)) : [];
				byte[] oNomeDaNula = Encoding.UTF8.GetBytes($"{Aspas}Conta{Aspas}: {Aspas}{LgnNula}{Aspas}");
				byte[] semONomeDaNula = Encoding.UTF8.GetBytes($"{Aspas}Conta{Aspas}: null");
				int ondeONomeDaNula = daNulaDeNovo.AsSpan().IndexOf(oNomeDaNula);
				if (ondeONomeDaNula >= 0)
					File.WriteAllBytes(Caminho(LgnNula),
						[.. daNulaDeNovo[..ondeONomeDaNula], .. semONomeDaNula, .. daNulaDeNovo[(ondeONomeDaNula + oNomeDaNula.Length)..]]);
				lidoAntes = Marco();
				entregueAntes = entreguesNaL9.Count;
				bool nulaLogou = ondeONomeDaNula >= 0 && Responde(d, LgnNula) && d.Slots != null && _logados.Values.Any(v => v.Conta is null);
				bool nulaSaiu = nulaLogou && Sai(d);
				List<string> daSemNome = LeuAte(lidoAntes);
				AfirmarLgn("L9g. **A CONTA SEM NOME NAO E ANUNCIADA** (o arquivo mexido a mao, com a conta nula): ela entra no servidor e sai da tela "
						   + "de selecao sem linha nenhuma da porta, e o servidor segue",
					nulaLogou && nulaSaiu && daSemNome.Count == 0 && SoProOlho(entregueAntes),
					$"sem o nome no arquivo {ondeONomeDaNula >= 0}; entrou {nulaLogou}; saiu {nulaSaiu}; o olho leu {Falas(daSemNome)}; "
					+ $"entregues: {Entregues(entregueAntes)}");

				// ---- L9h) o personagem de nome que quebraria a linha: a quebra, os separadores de linha e de paragrafo, e o que vira o texto
				string personagemDaLinha = $"Falsa{(char)10}[admin] x{(char)0x2028}y{(char)0x2029}z{(char)0x202E}w";
				const string limpoDaLinha = "Falsa?[admin] x?y?z?w";
				lidoAntes = Marco();
				entregueAntes = entreguesNaL9.Count;
				bool linhaEntrou = Responde(q, LgnLinha) && q.Slots != null && EntraNoMundo(q, personagemDaLinha);
				bool linhaSaiu = linhaEntrou && Sai(q);
				List<string> daLinha = LeuAte(lidoAntes);
				string[] esperadasDaLinha =
					[$"{LgnLinha} entrou no servidor.", $"{LgnLinha} entrou no jogo com {limpoDaLinha}.", $"{LgnLinha} ({limpoDaLinha}) saiu do jogo."];
				AfirmarLgn("L9h. **O NOME DO PERSONAGEM NAO QUEBRA A LINHA**: a quebra de linha, os separadores de linha e de paragrafo e o caractere "
						   + "que vira o texto saem como '?' -- o olho le as tres linhas inteiras, e so ele as recebe",
					linhaEntrou && linhaSaiu && daLinha.SequenceEqual(esperadasDaLinha) && SoProOlho(entregueAntes, esperadasDaLinha),
					$"entrou {linhaEntrou} (ouviu {Ouviu(q)}); saiu {linhaSaiu}; o olho leu {Falas(daLinha)}");

				// ---- L9i) as quatro linhas em ingles: o dicionario do disco, pelo tradutor do Core que o cliente usa na linha de sistema
				var inglesDaPorta = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
				List<string> emIngles = [.. new[] { entrouNoServidor, entrouNoJogo, saiuDoJogo, saiuDoServidor }.Select(t => inglesDaPorta.Traduzir(t))];
				string[] esperadoEmIngles = [$"{LgnQuebra} joined the server.", $"{LgnQuebra} joined the game as Quebrado.",
											 $"{LgnQuebra} (Quebrado) left the game.", $"{LgnQuebra} left the server."];
				AfirmarLgn("L9i. **AS QUATRO LINHAS TEM INGLES** no `lingua-en.json`, com a conta e o personagem como vieram",
					emIngles.SequenceEqual(esperadoEmIngles), Falas(emIngles));

				// ---- L9j) a parada do servidor e calada. POR ULTIMO: ela derruba todo mundo (a rede fica aberta; os clientes saem depois)
				bool bDeVolta = Responde(b, LgnQuebraGrafia) && b.Slots != null && EntraNoMundo(b, null);
				int entregueNaParada = entreguesNaL9.Count;
				int derrubados = DerrubarCadaJogadorNaParada();
				string naParada = Entregues(entregueNaParada);
				AfirmarLgn("L9j. **A PARADA DO SERVIDOR E CALADA**: ela derruba o olho e o Quebrado no mundo e a vizinha na tela de selecao, e nenhuma "
						   + "das tres saidas vira linha da porta pra ninguem",
					bDeVolta && derrubados == 2 && naParada.Length == 0 && _byPeer.Count == 0 && _logados.Count == 0,
					$"o Quebrado voltou {bDeVolta}; derrubados no mundo {derrubados}; entregues: {(naParada.Length == 0 ? "(nada)" : naParada)}");
				Sai(a, b, c, q, d);
			}
			finally
			{
				EscutaDeEntregas = entregasDeAntesDaL9;
				if (npcDaPorta != null && _players.ContainsKey(npcDaPorta.Id)) RemoverNpc(npcDaPorta);
			}
		}
		catch (Exception e)
		{
			AfirmarLgn("a bancada rodou ate o fim", false, e.ToString());
		}
		finally
		{
			ContaConectadaSoPeloNomeDeTeste = false;
			AccountStore.IlegivelViraNovaDeTeste = false;
			AccountStore.IlegivelSomeDoAdminDeTeste = false;
			AccountStore.IlegivelSomeDasListasDeTeste = false;
			AccountStore.PastaAoContrarioDeTeste = false;
			AccountStore.AvisoACadaListaDeTeste = false;
			AccountStore.AvisoACadaVarreduraDeTeste = false;
			AccountStore.SoltoESemNomeForaDoContasDeTeste = false;
			AccountStore.CopiaSaudavelSaiComoContaDeTeste = false;
			AccountStore.CopiaSaudavelSoSaiDasListasDeTeste = false;
			AccountStore.CopiaNaoEDitaDeTeste = false;
			AccountStore.CopiaPerdeProPersonagemDeTeste = false;
			AccountStore.EntreALeituraEAReaberturaDeTeste = null;
			EscutaDaContaIlegivel = null;
			trava.Set();
			if (semConta != null) _players.Remove(semConta.Id);
			mesa.Fecha();
			ApagarContasDaBancadaDoLogin(aSemNomeTambem: aSemNomeEMinha);
			DevolverAPastaLgn(caminhoDoAdminLog, adminLogDeAntes, mundoDaBancada, soltosDaBancada);
			_lgnRodando = false;
			GD.Print($"[login] ================ {_lgnOk} OK, {_lgnFalhou} FALHA(S) ================");
		}
	}
}
