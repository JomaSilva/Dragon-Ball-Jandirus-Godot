using Godot;
using LiteNetLib;

namespace Jandirus.Server;

/// <summary>
/// ============================ A PORTA DO LOGIN: A MESMA CONTA E O MESMO ARQUIVO, E A CONTA ILEGIVEL NAO E CONTA NOVA ============================
/// (2026-11-23, o pedido 244 do dono -- "Sim, consertar": os dois defeitos antigos do login que a revisao do pedido 243 achou.)
///
/// 1. DOIS NOMES, O MESMO ARQUIVO. O arquivo de uma conta e o nome dela saneado (`AccountStore.NomeDeArquivo`: minusculas, e tudo o que
///    nao e letra nem digito vira '_'), entao "joao!" e "joao_" abrem o `joao_.json`. A recusa "essa conta ja esta conectada" comparava
///    o nome DIGITADO com o nome das copias vivas: com a conta "joao_" dentro, quem digitasse "joao!" e a senha dela entrava de novo --
///    duas copias vivas do mesmo arquivo, cada uma regravando a outra, e dois corpos do mesmo personagem no mundo (porta pra duplicar
///    item, sem queda nenhuma). Medido em 2026-11-23 na `--loginteste`, com o defeito ligado: a outra grafia recebe a lista de vagas,
///    ficam duas copias vivas do arquivo e as duas entram no mundo com o mesmo personagem -- dois corpos.
///
///    A REGRA: a conta ja esta conectada quando uma copia viva tem o MESMO NOME (sem contar maiusculas, como sempre) OU O MESMO
///    ARQUIVO. As duas perguntas ficam porque nenhuma contem a outra -- medido no .NET 8 em 2026-11-23, letra a letra do plano basico:
///    ha nomes de arquivo igual e letras diferentes (toda a pontuacao; o sinal de kelvin e o `k`) e ha nomes que o resto do servidor
///    trata como a mesma conta (dono de obra, trono, copia viva: tudo por `OrdinalIgnoreCase`) com arquivos DIFERENTES (o sigma final e
///    o sigma; dezenove grupos de letras gregas e cirilicas). Sem a pergunta antiga, dois desses entrariam ao mesmo tempo.
///
/// 2. A CONTA ILEGIVEL. O `AccountStore.Carregar` devolve nulo pra conta que nao existe E pra conta cujo arquivo nao abre (JSON cortado,
///    arquivo vazio, erro do disco na leitura), e o login lia nulo como "conta nova": ela nascia de novo, com a senha de quem chegou,
///    e era GRAVADA POR CIMA da antiga. Medido em 2026-11-23 na `--loginteste`, com o defeito ligado: o login numa conta de 16.580
///    bytes com o arquivo cortado pela metade entrou com uma senha qualquer, recebeu a lista de vagas vazia, e o arquivo foi
///    regravado como uma conta nova de 562 bytes.
///
///    A REGRA: o login pergunta ao `AccountStore.Abrir`, que tem tres respostas. A conta ilegivel e recusada com
///    <see cref="MotivoDaContaIlegivel"/> antes da conta da senha (no `Login`) e de novo no fim dela (no `FecharOLogin`: o arquivo pode
///    estragar no meio), e o log do servidor diz o arquivo e o motivo. O arquivo FICA COMO ESTA: quem conserta e o dono do servidor.
///
/// 3. QUEM ADMINISTRA OUVE A MESMA VERDADE (2026-11-24, o pedido 245 do dono -- "Sim, ajustar"). O `--admin`, os comandos do terminal
///    e os verbos do painel que recebem uma conta liam o mesmo nulo do `Carregar`: pra conta ilegivel respondiam "a conta AINDA NAO
///    EXISTE ... entre uma vez no servidor com ela", "nao achei conta nem personagem" e "a conta nasce no primeiro login" -- o
///    contrario do que o login faz com ela. Medido em 2026-11-24 na `--loginteste`, com o defeito ligado: o `admin` do terminal
///    respondeu "nao achei conta nem personagem" e "a conta nasce no primeiro login: peca pra pessoa entrar uma vez no servidor";
///    o painel, "nao achei conta nem personagem" -- e "nao achei a conta desse jogador" pro `calar` em quem esta no mundo.
///
///    A REGRA: eles perguntam ao `AccountStore.AbrirSeForNomeDeConta` e dizem que o arquivo existe e nao abre (`AcharConta` e
///    `AdminCalar` no `GameServer.Admin.cs`, o `admin` do `GameServer.Terminal.cs`, o `--admin` no `GameServer.Anfitriao.cs`); a
///    linha do log e a mesma do login (<see cref="AnotarAContaIlegivel"/>). Nada e gravado.
///
/// 4. AS LISTAS MOSTRAM A CONTA ILEGIVEL (2026-11-24, o pedido 246 do dono -- "Sim, mostrar"). O `contas` e o `admins` do terminal e a
///    lista do painel de admin liam o `AccountStore.Todas()`, que pula calado o arquivo que nao abre: a conta sumia das tres, e quem
///    olhava concluia que ela nao existia -- com o login recusando a entrada e os comandos dizendo "o arquivo existe e nao abre".
///    Medido em 2026-11-24 na `--loginteste`, com o defeito ligado: com seis contas que abrem e tres arquivos de conta que nao abrem
///    na pasta, o `contas` respondeu "-- 6 conta(s) --" e as seis linhas, o `admins` uma linha so, e o pacote do painel saiu com 195
///    bytes, acabando onde a lista acaba -- os tres arquivos em lugar nenhum.
///
///    A REGRA: as tres perguntam ao <see cref="ContasDaLista"/> (o `AccountStore.Todas` que tambem devolve os ilegiveis, pelo juizo do
///    `Abrir`) e mostram o ARQUIVO, marcado -- o nome gravado dentro dele nao da pra ler. So o arquivo DE CONTA: o que algum nome de
///    conta abre. O arquivo de outro nome que alguem deixou na pasta (uma copia, "goku - Copia.json") nao e conta de ninguem -- login
///    nenhum chega nele -- e continua de fora. O terminal diz o motivo (e o console do dono
///    da maquina); o painel so marca, porque o motivo traz a pasta de saves (item 3). O log ganha a linha da conta ilegivel UMA VEZ por
///    arquivo e motivo enquanto ele estiver ilegivel: lista se pede a toda hora, e uma linha a cada abertura do painel seria o aviso
///    que ninguem le mais. O pacote do painel so cresce quando ha arquivo ilegivel -- sem nenhum, sai byte a byte o de antes --, e o
///    que cresce vem DEPOIS da lista: o cliente de antes le a lista de sempre e para.
///    (2026-11-24, o pedido 247 do dono -- "Sim, calar") E as tres listas nao repetem mais o aviso antigo da varredura, o
///    `[store] conta ilegivel` que saia na saida de erro a cada lista e por arquivo: ver o `AccountStore.Ler`. O arquivo que elas nao
///    mostram (o solto e o que abre sem nome de conta) fica sem aviso delas. As outras varreduras avisam, e desde o pedido 248 (o
///    dono, no mesmo dia: "Sim, uma vez") UMA VEZ por arquivo e motivo, e nao a cada varredura.
///    (2026-11-25, o pedido 249 do dono -- "Sim, mostrar") E o `contas` DO TERMINAL, so ele, mostra tambem esses dois, marcados e no
///    fim: `[SEM NOME]`, o arquivo de conta que abre sem nome de conta dentro, e `[SOLTO]`, o de nome que conta nenhuma abre -- com o
///    motivo quando nao abre, ou dizendo que abre sem nome, ou que traz uma conta dentro. E a copia de nome que uma conta abre
///    ("goku_backup.json" com a conta goku dentro) sai como `[OUTRO NOME]`. A linha do arquivo que traz dentro a conta de outro
///    arquivo diz que conta ele traz e se o arquivo do nome dela esta na pasta. Sem linha no log: nao sao conta ilegivel. O
///    `admins` e a lista do painel nao os mostram. Ver <see cref="ContasDaLista"/> e o `AccountStore.ArquivoAParte`.
///    (2026-11-25, o pedido 250 do dono -- "Sim, tirar") E A COPIA SAUDAVEL NAO E MAIS CONTA NAS TRES LISTAS. O arquivo que traz
///    dentro a conta de outro arquivo a varredura lia como mais uma conta: saia no `contas`, no `admins` e na lista do painel como
///    uma linha igual a da conta de verdade, sem marca. Agora as tres so contam como conta o arquivo que e o do proprio nome de
///    conta que traz; a copia fica so na linha marcada do `contas` (ver o `AccountStore.Ler`).
///    (2026-11-25, o pedido 251 do dono -- "Sim, consertar") E EM LEITURA NENHUMA DA PASTA a copia e conta: a faxina da subida e a
///    reciclagem de vaga a liam como a conta e a GRAVAVAM de volta pelo nome de dentro, por cima do arquivo de verdade; a busca por
///    nome de personagem dos comandos de admin achava a conta duas vezes e recusava por empate.
///    (2026-11-25, o pedido 252 do dono -- "Sim, avisar") E O COMANDO DE ADMIN QUE NAO ACHA A CONTA DIZ QUANDO ELA ESTA NUMA COPIA:
///    com o arquivo da conta renomeado (so a copia na pasta), o terminal, o painel e o `--admin` respondiam "nao achei conta nem
///    personagem" / "ainda nao existe" -- e mandavam entrar uma vez com ela, o que cria uma conta vazia. Agora dizem o arquivo que a
///    traz e que o arquivo dela nao esta na pasta. Ver o `GameServer.FrasesDaCopiaSemAConta` e o `AccountStore.CopiasSemAConta`.
///
/// O QUE NAO MUDA: as outras recusas e a ordem delas; a conta nova de verdade; e qualquer grafia que abre o arquivo de uma conta
/// continua entrando nela, com a senha dela, quando ninguem esta nela.
///
/// O QUE ESTA REGRA NAO FAZ: "o mesmo arquivo" e o mesmo NOME de arquivo, como a loja o escreve -- e exato no Linux do servidor
/// dedicado; num disco que junta nomes por conta propria (o Windows de quem hospeda) nao foi medido. O arquivo que abre como JSON mas
/// nao traz conta nenhuma, e o arquivo copiado a mao com o nome de outra conta dentro, ficam como eram (so nascem de mexida no disco).
/// E a recusa da conta ilegivel nao tem freio: cada pedido custa uma leitura do arquivo e um aviso no log (uma linha no jogo
/// exportado; no de debug o aviso leva o rastro junto), na thread do jogo -- o que o "pacote invalido" ja custava. Guardar o veredito
/// pouparia a leitura, e um veredito velho trancaria a conta ja consertada.
/// ================================================================================================================================================
/// </summary>
public sealed partial class GameServer
{
	/// <summary>
	/// DEFEITO INJETADO (bancada `--loginteste`): a conta conectada e procurada so pelo nome -- o jogo de antes do pedido 244. Lido pelo
	/// <see cref="ContaJaConectada"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool ContaConectadaSoPeloNomeDeTeste;

	/// <summary>
	/// O que ouve quem tenta entrar numa conta cujo arquivo nao abre. "Tente de novo" porque o arquivo pode estar bom e so nao deu pra
	/// ler naquele instante (aberto por outro programa). O cliente le a recusa com teto de 120 letras.
	/// </summary>
	internal const string MotivoDaContaIlegivel = "essa conta nao abriu no servidor -- tente de novo ou avise um administrador";

	/// <summary>A ultima linha de conta ilegivel que foi pro log do servidor -- pra bancada conferir o que o dono vai ler.</summary>
	internal string UltimoAvisoDeContaIlegivel { get; private set; } = "";

	/// <summary>
	/// ALGUEM JA ESTA NESTA CONTA? -- na tela de selecao (`_logados`) ou com um corpo no mundo (`_players`). "Nesta conta" e o mesmo nome
	/// OU o mesmo arquivo. A pergunta do arquivo pula quem nao tem conta: o corpo de conta VAZIA (todo NPC -- o arquivo do nome vazio e
	/// o `sem_nome`, e com ele na conta ninguem entraria numa conta chamada "sem nome") e a copia viva de conta NULA (um arquivo mexido
	/// a mao com `"Conta": null`: sem a guarda, o primeiro login depois dela estouraria e ninguem mais entraria).
	/// </summary>
	private bool ContaJaConectada(string conta)
	{
		string arquivo = AccountStore.NomeDeArquivo(conta);
		bool Mesma(string? viva) =>
			string.Equals(viva, conta, StringComparison.OrdinalIgnoreCase)
			|| (!ContaConectadaSoPeloNomeDeTeste && !string.IsNullOrEmpty(viva) && AccountStore.NomeDeArquivo(viva) == arquivo);
		return _logados.Values.Any(a => Mesma(a.Conta)) || _players.Values.Any(p => Mesma(p.Conta));
	}

	/// <summary>
	/// RECUSA O LOGIN NUMA CONTA ILEGIVEL e deixa no log do servidor o que o dono precisa pra consertar: o arquivo e o motivo. Um aviso
	/// por tentativa, como o da senha errada. O nome DIGITADO nao vai pra linha (ele vem do cliente e pode trazer quebra de linha): vai o
	/// nome do arquivo, que e o que o dono procura. E a linha nao manda apagar as cegas: o arquivo que nao deu pra ler pode estar bom, e
	/// a conta que nasce de novo e de quem entrar primeiro.
	/// </summary>
	private void RecusarAContaIlegivel(NetPeer peer, string conta, string porque)
	{
		Recusar(peer, MotivoDaContaIlegivel);
		AnotarAContaIlegivel($"{peer.Address} tentou entrar", conta, porque, "O login foi recusado e o arquivo ficou como esta.");
	}

	/// <summary>
	/// (2026-11-24, o pedido 245) A LINHA DO LOG de toda porta que topa com a conta ilegivel: o login, acima, e os comandos de admin que
	/// recebem uma conta. Uma so, pro dono achar todas com o mesmo `grep "CONTA ILEGIVEL"` e ler o mesmo conselho.
	/// </summary>
	/// <param name="quemPediu">O comeco da frase: quem foi atras da conta ("... e o arquivo x.json nao abre como conta").</param>
	/// <param name="desfecho">O que essa porta fez, ou deixou de fazer, numa frase inteira.</param>
	private void AnotarAContaIlegivel(string quemPediu, string conta, string porque, string desfecho) =>
		AnotarOArquivoIlegivel(quemPediu, AccountStore.NomeDeArquivo(conta) + ".json", porque, desfecho);

	/// <summary>
	/// (2026-11-24, o pedido 246) A MESMA LINHA, pra quem tem o ARQUIVO na mao e nao um nome de conta: as listas de contas, que mostram
	/// o que acharam na pasta (o nome do arquivo nao passa de novo pelo saneamento -- ele mudaria um nome que so existe no disco).
	/// </summary>
	private void AnotarOArquivoIlegivel(string quemPediu, string arquivo, string porque, string desfecho)
	{
		UltimoAvisoDeContaIlegivel =
			$"[server] CONTA ILEGIVEL: {quemPediu} e o arquivo {arquivo} nao abre como conta "
			+ $"({porque}). {desfecho} Se o motivo for de LEITURA (arquivo em uso, sem permissao), ele "
			+ "pode estar bom: nao apague. Se for o CONTEUDO, restaure uma copia boa; sem copia, apagar o arquivo faz a conta nascer de novo, "
			+ "VAZIA e com a senha de quem entrar primeiro -- combine a hora com o dono dela.";
		EscutaDaContaIlegivel?.Add(UltimoAvisoDeContaIlegivel);
		GD.PushWarning(UltimoAvisoDeContaIlegivel);
	}

	/// <summary>A BANCADA ESCUTA AQUI cada linha de conta ilegivel que vai pro log, na ordem (`--loginteste`): uma lista escreve varias. Nula em jogo.</summary>
	internal static List<string>? EscutaDaContaIlegivel;

	// =====================================================================
	// 4. AS LISTAS DE CONTAS (o pedido 246)
	// =====================================================================
	/// <summary>
	/// UM ARQUIVO DE CONTA ILEGIVEL, como uma lista o mostra: o nome do arquivo sem o `.json` (so letras, digitos e '_': e o nome que
	/// alguma conta abre), o motivo (sem caractere de controle: ele pode repetir o que esta escrito DENTRO do arquivo), e se alguem esta
	/// com a conta dele agora -- com corpo no mundo (<paramref name="NoMundo"/>, o "online" do painel) ou tambem na tela de selecao
	/// (<paramref name="EmUso"/>, o do terminal).
	/// </summary>
	private readonly record struct IlegivelNaLista(string Arquivo, string Porque, bool NoMundo, bool EmUso);

	/// <summary>O que as listas ja deixaram no log: arquivo + motivo. Ver <see cref="ContasDaLista"/>.</summary>
	private readonly HashSet<string> _ilegiveisQueAsListasAnotaram = new(StringComparer.Ordinal);

	/// <summary>
	/// O QUE O `contas` E O `admins` DO TERMINAL E A LISTA DO PAINEL MOSTRAM: as contas que abrem e, a parte, os arquivos de conta que
	/// nao abrem -- de UMA varredura da pasta (`AccountStore.Todas`).
	///
	/// A LINHA DO LOG SAI UMA VEZ por arquivo e motivo: na primeira lista que o mostra. Enquanto o arquivo continuar ilegivel pelo mesmo
	/// motivo, as listas seguintes so o marcam; consertado (ou com outro motivo), ele sai da conta, e a linha volta se ele estragar de
	/// novo. O login e os comandos de admin continuam avisando a cada tentativa, como antes.
	/// </summary>
	/// <param name="quemPediu">O comeco da linha do log: qual lista ("o terminal listou as contas").</param>
	/// <param name="aParte">
	/// (2026-11-25, o pedido 249) A lista que o `contas` do terminal passa pra encher com os arquivos a parte -- o solto, o que abre
	/// sem nome de conta e o de outro nome (`AccountStore.ArquivoAParte`) --, em ordem de nome. Nula pro `admins` e pro painel, que
	/// nao os mostram.
	/// </param>
	private List<AccountSave> ContasDaLista(string quemPediu, out List<IlegivelNaLista> ilegiveis, List<AccountStore.ArquivoAParte>? aParte = null)
	{
		ilegiveis = [];
		if (_store == null) return [];
		List<AccountSave> contas = _store.Todas(out List<AccountStore.ArquivoIlegivel> achados, aParte);

		var deAgora = new HashSet<string>(StringComparer.Ordinal);
		foreach (AccountStore.ArquivoIlegivel a in achados)
		{
			IlegivelNaLista i = NaLista(a);
			ilegiveis.Add(i);

			string chave = a.Nome + "\n" + a.Porque;
			deAgora.Add(chave);
			if (_ilegiveisQueAsListasAnotaram.Add(chave))
				AnotarOArquivoIlegivel(quemPediu, i.Arquivo + ".json", i.Porque,
					i.NoMundo
						? "A conta sai MARCADA nas listas. O dono dela esta no jogo: a saida dele, ou a proxima gravacao do personagem, "
						  + "regrava o arquivo inteiro a partir da copia viva."
						: "A conta sai MARCADA nas listas: o login dela e recusado e os comandos de admin nao a mudam. O arquivo ficou como esta.");
		}
		_ilegiveisQueAsListasAnotaram.IntersectWith(deAgora);
		return contas;
	}

	/// <summary>O arquivo que a loja achou, como a lista o mostra: o motivo sem caractere de controle, e com quem esta na conta dele agora.</summary>
	private IlegivelNaLista NaLista(AccountStore.ArquivoIlegivel a)
	{
		// (quem esta na conta e procurado pelo nome que a LOJA escreve: o que o disco deu pode trazer maiuscula -- no Windows o
		// `Goku.json` e o arquivo da conta goku --, e com ele cru o dono no jogo nunca sairia como online)
		string daLoja = AccountStore.NomeDeArquivo(a.Nome);
		bool noMundo = ArquivoDeContaEmUso(daLoja, soNoMundo: true);
		return new IlegivelNaLista(a.Nome, SemControle(a.Porque), noMundo, noMundo || ArquivoDeContaEmUso(daLoja, soNoMundo: false));
	}

	/// <summary>
	/// ALGUMA COPIA VIVA E DA CONTA DESTE ARQUIVO? Pelo nome de arquivo que a loja escreve, exato. Pula quem nao tem conta (a vazia de
	/// todo NPC, cujo arquivo seria o `sem_nome`, e a nula), como o <see cref="ContaJaConectada"/>.
	/// </summary>
	private bool ArquivoDeContaEmUso(string arquivo, bool soNoMundo)
	{
		bool Dele(string? viva) => !string.IsNullOrEmpty(viva) && AccountStore.NomeDeArquivo(viva) == arquivo;
		return _players.Values.Any(p => Dele(p.Conta)) || (!soNoMundo && _logados.Values.Any(a => Dele(a.Conta)));
	}

	private static string SemControle(string texto) => string.Concat(texto.Select(c => char.IsControl(c) ? '?' : c));

	/// <summary>
	/// ============================ A PORTA DIZ QUEM PASSA (2026-12-09, os pedidos 351 e 358 do dono) ============================
	/// *"faca uma mensagem global de q tal jogador entrou com tal personagem, e tb quando ele desconectar do jogo"* e *"ao entrar no
	/// server tem um aviso com a conta e ao entrar com personagem tb"*. Quatro passagens, uma linha de sistema cada:
	///   - "conta entrou no servidor." -- o login aceito (`FecharOLogin`), depois de TODA recusa: a senha errada, a conta ja conectada,
	///     a ilegivel, a banida e o login que nao chegou ao fim nao passam por aqui, e nao viram linha nenhuma;
	///   - "conta entrou no jogo com personagem." -- o corpo entra no `_byPeer` (`Entrar`);
	///   - "conta (personagem) saiu do jogo." -- o corpo sai do `_byPeer` (`Drop`): toda saida do mundo passa por la (a queda, o
	///     "Sair", o kick, o ban, a absorcao do Namekuseijin, a reencarnacao pelo Enma);
	///   - "conta saiu do servidor." -- quem estava na tela de selecao caiu (`Drop`).
	/// QUEM LE: todo jogador no mundo (`Jogadores`) menos quem passa (`quem`) -- a tela de selecao nao tem chat, e NPC nao le. O NOME
	/// DA CONTA e o que o arquivo guarda (`acc.Conta`, `pl.Conta`), e nao a grafia digitada. A conta SEM NOME (o arquivo mexido a mao,
	/// com `"Conta": null`) nao e anunciada. A PARADA do servidor e calada: ela derruba todo mundo de uma vez, com a rede aberta, e cada
	/// um leria a saida dos outros um instante antes de sair tambem (a limpeza total ja esvazia as listas antes de a saida rodar).
	/// O TEXTO INTEIRO perde o que quebraria a linha do chat ou a desenharia de tras pra frente: o nome do personagem aceita quase tudo
	/// (`CharacterDraft.Validar` so confere o tamanho). Ver `--loginteste`, a L9.
	/// </summary>
	private void AnunciarAPorta(string? conta, string? personagem, PassagemDaPorta passagem, ServerPlayer? quem = null)
	{
		if (string.IsNullOrEmpty(conta)) return;   // a conta sem nome: nao ha o que dizer
		if (_paradaEmCurso) return;   // a parada derruba todo mundo de uma vez: calada
		string texto = passagem switch
		{
			PassagemDaPorta.EntrouNoServidor => $"{conta} entrou no servidor.",
			PassagemDaPorta.EntrouNoJogo => $"{conta} entrou no jogo com {personagem}.",
			PassagemDaPorta.SaiuDoJogo => $"{conta} ({personagem}) saiu do jogo.",
			_ => $"{conta} saiu do servidor.",
		};
		texto = string.Concat(texto.Select(c => QuebraALinhaDaPorta(c) ? '?' : c));
		foreach (ServerPlayer o in Jogadores)
			if (o != quem) Avisar(o, texto);
	}

	/// <summary>(2026-12-09, os pedidos 351 e 358) As quatro passagens da porta. Ver <see cref="AnunciarAPorta"/>.</summary>
	private enum PassagemDaPorta { EntrouNoServidor, EntrouNoJogo, SaiuDoJogo, SaiuDoServidor }

	/// <summary>
	/// (2026-12-09, os pedidos 351 e 358) O CARACTERE QUE A LINHA DA PORTA NAO LEVA, e vira '?': o de controle (a quebra de linha), os
	/// separadores de linha e de paragrafo (que o chat tambem quebra) e o de formato invisivel (o que vira o texto de tras pra frente).
	/// </summary>
	private static bool QuebraALinhaDaPorta(char c) => char.IsControl(c)
		|| char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator
		|| char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format;
}
