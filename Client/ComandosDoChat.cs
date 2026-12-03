using Godot;
using Jandirus.Core.Verbos;

namespace Jandirus.Client;

/// <summary>
/// ============================ OS COMANDOS DE ADMIN DO CHAT, DO LADO DE QUEM DIGITA (2026-11-26, o pedido 257) ============================
/// O dono: *"permita q adm possa usar os verbs via comandos no chat assim como no minecraft /tp pra teleportar em um jogador,
/// /bring pra puxar alguem pra vc teleportando, basicamente todos os verbs atuais e futuros tendo a opcao de serem comandos no chat"*.
///
/// A TABELA mora no Core (`ComandosDeAdmin`), porque o servidor tambem a le. Aqui fica o que so o cliente sabe:
///   * QUEM VE: so quem e admin (<see cref="Verbos.SouAdmin"/>, perguntado a cada tecla e a cada ENTER -- quem deixa de ser admin no
///     meio da sessao deixa de ver na hora). Pra quem nao e, <see cref="Visiveis"/> devolve nada: o chat nao sugere, o `/tp` continua
///     "comando desconhecido" e nenhum pacote sai (*"os jogadores n sabem e n devem saber"*);
///   * OS VERBS DA LISTA: todo verb da aba Admin que nenhuma linha da tabela atende vira comando sozinho, pelo nome dele sem espacos
///     (<see cref="ComandosDeAdmin.Apelido"/>), e roda o que o botao roda. E o "atuais e futuros": registrou o verb, ele ja se digita;
///   * QUEM E O JOGADOR DIGITADO: o nome vira o ID de quem esta online com aquele nome (<see cref="Jogador"/>) -- e o id que o
///     servidor recebe, como o do alvo marcado. "eu" e "alvo" so valem quando ninguem online se chama assim;
///   * OS VALORES de cada argumento (quem esta online, as formas, os climas...), pro chat completar.
/// A permissao continua sendo do servidor (`GameServer.Verbos.cs`): o que sai daqui e o mesmo `C2S.Verbo` do botao.
/// =========================================================================================================================================
/// </summary>
public static class ComandosDoChat
{
	/// <summary>O `/help`: so do cliente -- lista os comandos, ou explica um.</summary>
	private static readonly ComandoDeAdmin Ajuda = new("help", "", "Lista os comandos de admin; com o nome de um, explica esse.")
	{
		Argumentos = [new ArgumentoDeComando("comando", TipoDeArgumento.Texto, Opcional: true)],
		Apelidos = ["ajuda", "comandos"],
	};

	/// <summary>" &lt;jogador&gt; [forca]": os argumentos de um comando como a dica os mostra, com o nome de cada um na lingua da tela.</summary>
	public static string Argumentos(ComandoDeAdmin c) =>
		string.Concat(c.Argumentos.Select(a => " " + Idioma.T(a.Opcional ? $"[{a.Nome}]" : $"<{a.Nome}>")));

	/// <summary>"/tp &lt;jogador&gt;": o uso inteiro de um comando.</summary>
	public static string Uso(ComandoDeAdmin c) => "/" + c.Nome + Argumentos(c);

	/// <summary>A linha da tabela que atende este verb da lista (pelo NOME dele), ou nulo.</summary>
	private static ComandoDeAdmin? DaTabela(Verbo v) => ComandosDeAdmin.Todos.FirstOrDefault(c => Array.IndexOf(c.Verbos, v.Nome) >= 0);

	/// <summary>
	/// OS COMANDOS QUE ESTE CLIENTE PODE DIGITAR AGORA: a tabela, a ajuda, e um por verb da lista de admin que a tabela nao atende.
	/// Vazia pra quem nao e admin.
	/// </summary>
	public static List<ComandoDeAdmin> Visiveis()
	{
		var lista = new List<ComandoDeAdmin>();
		if (!Verbos.SouAdmin) return lista;

		lista.AddRange(ComandosDeAdmin.Todos);
		lista.Add(Ajuda);
		foreach (Verbo v in Verbos.Da(Verbos.Admin))
		{
			if (v.Acionar == null || DaTabela(v) != null) continue;
			string apelido = ComandosDeAdmin.Apelido(v.Nome);
			// (o apelido que ja e de outro comando nao entra: seria tomar o nome dele. A bancada acusa -- `ProblemasDeTeste`.)
			if (apelido.Length == 0 || ComandosDeAdmin.Achar(apelido, lista) != null) continue;
			lista.Add(new ComandoDeAdmin(apelido, "", v.Descricao) { Verbos = [v.Nome] });
		}
		return lista;
	}

	/// <summary>
	/// OS VALORES QUE UM ARGUMENTO ACEITA, pro chat completar. O jogador e a conta vem das listas que o servidor so manda a admin
	/// (`S2C.Online`, `S2C.Contas`); o resto, dos catalogos que o cliente ja carrega.
	/// </summary>
	public static IEnumerable<ValorDeArgumento> Valores(ArgumentoDeComando a)
	{
		GameClient? cli = GameClient.Instance;
		if (ReferenceEquals(a, Ajuda.Argumentos[0])) return Visiveis().Select(c => new ValorDeArgumento(c.Nome));
		// O JOGADOR: as duas palavras que valem por um ("eu", "alvo") e quem esta online, cada um com a zona em que esta. A palavra
		// que e o NOME de alguem online nao entra como palavra (o <see cref="Jogador"/> a leria como o nome): entra a outra ("me").
		// No jogador-OU-conta (o `/mute`), as contas do servidor vem depois.
		if (a.Tipo is TipoDeArgumento.Jogador or TipoDeArgumento.JogadorOuConta)
		{
			var quem = new List<ValorDeArgumento>();
			if (Livre(ComandosDeAdmin.Eu, cli) is { } eu) quem.Add(new ValorDeArgumento(eu, Idioma.T("(você)")));
			if (Livre(ComandosDeAdmin.Alvo, cli) is { } alvo) quem.Add(new ValorDeArgumento(alvo, Idioma.T("(quem está marcado)")));
			if (cli != null) quem.AddRange(cli.Online.Select(o => new ValorDeArgumento(o.Nome, o.Onde)));
			if (cli != null && a.Tipo == TipoDeArgumento.JogadorOuConta) quem.AddRange(cli.Contas.Select(c => new ValorDeArgumento(c.Conta)));
			return quem;
		}
		IEnumerable<string> nomes = a.Tipo switch
		{
			TipoDeArgumento.Conta => (cli?.Contas.Select(c => c.Conta) ?? []).Concat(cli?.Online.Select(o => o.Nome) ?? []),
			TipoDeArgumento.Forma => Jandirus.Core.Forms.Catalogo.Todas.Select(d => d.Id),
			TipoDeArgumento.Clima => Enum.GetNames<Jandirus.Core.World.TipoDeClima>(),
			TipoDeArgumento.Skill => MenuJogo.CatalogoPublico()?.Todas.Select(s => s.Nome) ?? [],
			TipoDeArgumento.Cargo => Jandirus.Core.Ranks.Cargos.Todos.Select(r => r.Chave),
			// a lista de sagas so existe depois de o admin a pedir (o `/sagas`, ou o cartao da aba): cada item e "id|descricao"
			TipoDeArgumento.Saga => cli?.Escolhas is { Verbo: "admin_sagas" } sagas ? sagas.Itens.Select(i => i.Split('|')[0]) : [],
			TipoDeArgumento.Opcao => a.Opcoes,
			// (as ferramentas de teste) os campos da ficha e os lugares do `/planet`: listas do Core
			TipoDeArgumento.Campo => CamposDaFicha.Legiveis,
			TipoDeArgumento.CampoEditavel => CamposDaFicha.Editaveis,
			TipoDeArgumento.Lugar => LugaresDoAdmin.Todos,
			_ => [],
		};
		// O PLANETA MORTO: a chave e o que o servidor le (a de um mundo gerado e "#semente"), e o nome e o que o admin reconhece
		if (a.Tipo == TipoDeArgumento.PlanetaMorto)
			return cli == null ? [] : MenuJogo.PlanetasDestruidos(cli.Mortos).Select(m => new ValorDeArgumento(m.Chave, m.Nome));
		// O ITEM: o id e o que o servidor le, e o nome (na lingua da tela) e o que o admin reconhece
		if (a.Tipo == TipoDeArgumento.Item) return ItensDoAdmin.Todos.Select(i => new ValorDeArgumento(i.Id, Idioma.T(i.Nome)));
		// O MOLDE DE NPC: a lista so existe depois de o admin a pedir (o `/npc` sem nada): cada item e "id|nome", e o nome sai na lingua da tela
		if (a.Tipo == TipoDeArgumento.Molde)
			return cli?.Escolhas is { Verbo: "admin_npc" } moldes
				? moldes.Itens.Select(i => i.Split('|', 2)).Select(p => new ValorDeArgumento(p[0], p.Length > 1 ? Idioma.T(p[1]) : ""))
				: [];
		return nomes.Select(n => new ValorDeArgumento(n));
	}

	private static bool EhUmDe(string[] palavras, string texto) =>
		Array.Exists(palavras, p => string.Equals(p, texto, StringComparison.OrdinalIgnoreCase));

	/// <summary>
	/// A primeira destas palavras que NAO e o nome de ninguem online (nulo = todas sao) -- a da lingua da tela na frente: "eu" e
	/// "alvo" em portugues, "me" e "target" em ingles. As duas valem nas duas linguas; isto e so o que o chat SUGERE.
	/// </summary>
	private static string? Livre(string[] palavras, GameClient? cli) =>
		(Idioma.EmIngles ? Enumerable.Reverse(palavras) : palavras)
			.FirstOrDefault(p => cli == null || !cli.Online.Exists(o => string.Equals(o.Nome, p, StringComparison.OrdinalIgnoreCase)));

	/// <summary>
	/// O JOGADOR DIGITADO VIRA O ID DELE, SEMPRE -- o nome nunca viaja. O servidor acha o alvo pelo id (o do alvo marcado) ou pelo nome,
	/// e o nome tem armadilha: o que parece numero ("12") e lido como id, um corpo sem dono pode ter o nome de um jogador, e nos verbs
	/// de alvo opcional o nome errado cai em QUEM USA (o "/heal Mria" curaria o admin). Entao, na ordem: `#12` e o id 12; o nome EXATO
	/// de quem esta online e o id dele (dois com o mesmo nome: recusa, e mostra os ids); "eu" sou eu e "alvo" e quem esta marcado -- so
	/// se ninguem online se chama assim; e o que nao e de ninguem e recusado AQUI. Nulo = recusado, com o motivo ja dito.
	/// </summary>
	/// <param name="ouConta">O argumento tambem aceita o nome de uma conta (o `/mute`): o que nao e de ninguem online viaja como veio.</param>
	private static string? Jogador(GameClient cli, string texto, string comando, bool ouConta)
	{
		if (texto.Length == 0) return "";
		if (texto[0] == '#')
		{
			if (int.TryParse(texto[1..], out int id) && id > 0) return id.ToString();
			Chat.Sistema($"/{comando}: '{texto}' nao e um id (escreva # e o numero).");
			return null;
		}

		List<GameClient.OnlineInfo> iguais = [.. cli.Online.Where(o => string.Equals(o.Nome, texto, StringComparison.OrdinalIgnoreCase))];
		if (iguais.Count == 1) return iguais[0].Id.ToString();
		if (iguais.Count > 1)
		{
			Chat.Sistema($"ha {iguais.Count} jogadores chamados '{texto}' online -- use o id: " + string.Join(", ", iguais.Select(o => "#" + o.Id)) + ".");
			return null;
		}
		if (EhUmDe(ComandosDeAdmin.Eu, texto)) return cli.LocalId.ToString();
		if (EhUmDe(ComandosDeAdmin.Alvo, texto))
		{
			if (cli.AlvoId != 0) return cli.AlvoId.ToString();
			Chat.Sistema("marque alguem antes (duplo clique nele).");
			return null;
		}
		if (ouConta) return texto;
		// O NOME QUE NAO E DE NINGUEM ONLINE NAO SAI DAQUI. A lista e pedida de novo: quem entrou neste instante aparece na proxima.
		cli.SendVerbo("admin_online");
		Chat.Sistema(int.TryParse(texto, out _)
			? $"nao ha ninguem online chamado '{texto}' (pra um id, escreva #{texto})."
			: $"nao ha ninguem online chamado '{texto}'.");
		return null;
	}

	/// <summary>
	/// A LINHA DIGITADA E UM COMANDO DE ADMIN? Se for, faz (ou explica por que nao) e devolve verdadeiro. Falso = nao e comigo: o
	/// chat segue (os canais, e por fim o "comando desconhecido" -- que e o que quem nao e admin le pra qualquer um destes).
	/// </summary>
	public static bool Executar(string linha)
	{
		if (!ComandosDeAdmin.EhComando(linha)) return false;
		List<ComandoDeAdmin> visiveis = Visiveis();
		LinhaLida lida = ComandosDeAdmin.Ler(linha, visiveis);
		if (lida.Comando is not { } c) return false;

		switch (lida.Erro)
		{
			case ErroDeLinha.Falta:
				Chat.Sistema($"uso: {Uso(c)} -- {c.Descricao}");
				return true;
			case ErroDeLinha.Sobra:
				Chat.Sistema($"/{c.Nome} nao leva argumento (sobrou: {lida.Detalhe}).");
				return true;
			case ErroDeLinha.NaoENumero:
				Chat.Sistema($"/{c.Nome}: '{lida.Detalhe}' nao e numero. Uso: {Uso(c)}");
				return true;
		}

		if (ReferenceEquals(c, Ajuda)) { Explicar(lida.Args[0], visiveis); return true; }

		if (c.Fio.Length == 0)
		{
			// O VERB DA LISTA, pelo botao dele: indisponivel agora, diz -- como o botao apagado diria.
			if (Verbos.Da(Verbos.Admin).FirstOrDefault(v => v.Nome == c.Verbos[0]) is not { Acionar: { } acao } verb) return false;
			if (verb.PodeAgora) acao();
			else Chat.Sistema($"/{c.Nome}: nao da agora.");
			return true;
		}

		if (GameClient.Instance is not { } cli) return true;
		string[] args = (string[])lida.Args.Clone();
		for (int i = 0; i < args.Length; i++)
		{
			if (c.Argumentos[i].Tipo is not (TipoDeArgumento.Jogador or TipoDeArgumento.JogadorOuConta)) continue;
			if (Jogador(cli, args[i], c.Nome, c.Argumentos[i].Tipo == TipoDeArgumento.JogadorOuConta) is not { } resolvido) return true;
			args[i] = resolvido;
		}

		string arg = c.ArgDoFio(args);
		if (arg.Length > Jandirus.Net.Protocol.MaxArgDeVerbo)
		{
			Chat.Sistema($"/{c.Nome}: o comando ficou comprido demais ({arg.Length} letras; cabem {Jandirus.Net.Protocol.MaxArgDeVerbo}).");
			return true;
		}
		cli.SendVerbo(c.Fio, arg);
		return true;
	}

	/// <summary>O `/help`: sem nome, a lista (so os nomes, em poucas linhas); com nome, o uso, a explicacao e os outros nomes dele.</summary>
	private static void Explicar(string qual, List<ComandoDeAdmin> visiveis)
	{
		if (qual.Length == 0)
		{
			Chat.Sistema($"comandos de admin ({visiveis.Count}) -- digite / e o comeco do nome, e Tab completa:");
			const int PorLinha = 10;
			List<string> nomes = [.. visiveis.Select(c => "/" + c.Nome).Order(StringComparer.Ordinal)];
			for (int i = 0; i < nomes.Count; i += PorLinha)
				Chat.Sistema(string.Join("  ", nomes.Skip(i).Take(PorLinha)));
			Chat.Sistema("no lugar de um jogador: o nome dele, eu, alvo (quem esta marcado) ou #id.");
			return;
		}

		if (ComandosDeAdmin.Achar(qual.Trim().TrimStart('/'), visiveis) is not { } c)
		{
			Chat.Sistema($"nao ha comando de admin chamado '{qual}'.");
			return;
		}
		Chat.Sistema($"uso: {Uso(c)} -- {c.Descricao}");
		List<string> outros = [.. c.Nomes.Where(n => n != c.Nome).Select(n => "/" + n)];
		if (outros.Count > 0) Chat.Sistema("tambem se digita: " + string.Join(", ", outros));
	}

	// =====================================================================
	// SUPERFICIE DE BANCADA (`--diagadmin`)
	// =====================================================================
	/// <summary>
	/// O QUE ESTA ERRADO ENTRE A TABELA, OS VERBS DA LISTA E OS CANAIS DO CHAT (vazio = nada). Tres coisas que um verb novo, ou um
	/// comando novo, pode quebrar sem ninguem ver:
	///   * um verb da lista SEM comando: nenhuma linha o atende e o apelido dele ja e de outro comando;
	///   * uma linha que atende um verb que NAO EXISTE mais na lista (o verb mudou de nome);
	///   * um nome de comando igual a um CANAL do chat (`/s`, `/w`, `/me`...) ou a uma das palavras que valem por um jogador: o
	///     comando de admin roda antes dos canais, e tomaria o lugar dele -- so pra quem e admin.
	/// </summary>
	public static List<string> ProblemasDeTeste()
	{
		var problemas = new List<string>();
		List<Verbo> verbs = [.. Verbos.Da(Verbos.Admin).Where(v => v.Acionar != null)];
		List<ComandoDeAdmin> visiveis = Visiveis();

		foreach (Verbo v in verbs)
		{
			int linhas = ComandosDeAdmin.Todos.Count(c => Array.IndexOf(c.Verbos, v.Nome) >= 0);
			if (linhas > 1) problemas.Add($"o verb \"{v.Nome}\" e atendido por {linhas} linhas da tabela");
			if (linhas == 0 && !visiveis.Exists(c => c.Fio.Length == 0 && c.Verbos.Length == 1 && c.Verbos[0] == v.Nome))
				problemas.Add($"o verb \"{v.Nome}\" ficou SEM comando: o apelido dele (/{ComandosDeAdmin.Apelido(v.Nome)}) ja e de outro");
		}
		foreach (ComandoDeAdmin c in ComandosDeAdmin.Todos)
			foreach (string nome in c.Verbos)
				if (!verbs.Exists(v => v.Nome == nome)) problemas.Add($"/{c.Nome} atende o verb \"{nome}\", que nao esta na lista da aba Admin");

		var reservados = new HashSet<string>(Chat.NomesDosCanais.Concat(ComandosDeAdmin.Eu).Concat(ComandosDeAdmin.Alvo), StringComparer.OrdinalIgnoreCase);
		var vistos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (ComandoDeAdmin c in visiveis)
			foreach (string nome in c.Nomes)
			{
				if (reservados.Contains(nome)) problemas.Add($"/{nome} (de /{c.Nome}) e nome de canal do chat, ou vale por um jogador");
				if (!vistos.TryAdd(nome, c.Nome)) problemas.Add($"/{nome} e de dois comandos: /{vistos[nome]} e /{c.Nome}");
			}
		return problemas;
	}
}
