namespace Jandirus.Core.Verbos;

/// <summary>De que lista saem as sugestoes de um argumento de comando. Quem conhece as listas e o cliente (`Client/ComandosDoChat.cs`).</summary>
public enum TipoDeArgumento
{
	/// <summary>Texto livre (uma frase, um codigo): nada a sugerir.</summary>
	Texto,
	/// <summary>Um numero. A linha que traz outra coisa no lugar dele e recusada antes de sair do cliente.</summary>
	Numero,
	/// <summary>Um jogador online, pelo nome do personagem. "eu" e quem digita, "alvo" e quem esta marcado, "#12" e o id 12.</summary>
	Jogador,
	/// <summary>Uma conta do servidor -- ou o nome de um personagem dela (online ou nao).</summary>
	Conta,
	/// <summary>
	/// Um jogador online (lido como o <see cref="Jogador"/>: o nome exato, "eu", "alvo", "#12" -- e viaja o ID) OU, se o texto nao e
	/// de ninguem online, o nome de uma conta (viaja como foi digitado). E o do `/mute`, que cala quem esta na tela e quem ja saiu.
	/// </summary>
	JogadorOuConta,
	/// <summary>O id de uma forma do catalogo ("base" volta ao normal).</summary>
	Forma,
	/// <summary>Um tipo de clima.</summary>
	Clima,
	/// <summary>O nome de uma skill.</summary>
	Skill,
	/// <summary>A chave de um cargo.</summary>
	Cargo,
	/// <summary>O id de uma saga.</summary>
	Saga,
	/// <summary>A chave de um planeta destruido.</summary>
	PlanetaMorto,
	/// <summary>Uma das <see cref="ArgumentoDeComando.Opcoes"/> do proprio argumento.</summary>
	Opcao,
	/// <summary>(pedido 257, as ferramentas de teste) O nome de um campo simples da ficha: os que o `/get` le (`CamposDaFicha.Legiveis`).</summary>
	Campo,
	/// <summary>...e os que o `/set` escreve, os de base na frente (`CamposDaFicha.Editaveis`).</summary>
	CampoEditavel,
	/// <summary>O id de um item que se da (`ItensDoAdmin`).</summary>
	Item,
	/// <summary>O nome de um lugar do `/planet` (`LugaresDoAdmin`).</summary>
	Lugar,
	/// <summary>O id de um molde de NPC. A lista vem do servidor (o cliente nao le o `npcs.json`): existe depois de um `/npc` sem nada.</summary>
	Molde,
}

/// <summary>Um argumento de um comando de chat: o nome que a dica mostra, de onde vem a sugestao, e se pode faltar.</summary>
public sealed record ArgumentoDeComando(string Nome, TipoDeArgumento Tipo, bool Opcional = false)
{
	/// <summary>As escolhas de um <see cref="TipoDeArgumento.Opcao"/>.</summary>
	public string[] Opcoes { get; init; } = [];

	/// <summary>O que vai no fio no lugar do opcional que faltou, QUANDO outro argumento do comando veio (o "0" de "quem usa").</summary>
	public string Padrao { get; init; } = "";
}

/// <summary>
/// UM COMANDO DE ADMIN DO CHAT: `/nome argumentos` vira um `C2S.Verbo` (o <see cref="Fio"/> e o `arg` que o
/// <see cref="ArgDoFio"/> monta). A permissao continua sendo do servidor (`GameServer.Verbos.cs`): isto so traduz.
/// </summary>
/// <param name="Nome">Como se digita, sem a barra e em minusculas.</param>
/// <param name="Fio">O `cmd` do `C2S.Verbo`. Vazio = comando so do cliente (um verb sem linha nesta tabela, a ajuda).</param>
/// <param name="Descricao">Uma linha, em portugues (o cliente passa pelo tradutor).</param>
public sealed record ComandoDeAdmin(string Nome, string Fio, string Descricao)
{
	public ArgumentoDeComando[] Argumentos { get; init; } = [];

	/// <summary>Outros nomes do mesmo comando (o nome em portugues, o costume de outro jogo).</summary>
	public string[] Apelidos { get; init; } = [];

	/// <summary>
	/// OS VERBS DA LISTA da aba Admin que este comando atende, pelo NOME exato deles. O apelido de cada um
	/// (<see cref="ComandosDeAdmin.Apelido"/>) tambem chama o comando. E pelo nome, e nao por o apelido calhar igual, que a
	/// bancada sabe que um verb novo nao foi engolido por um comando velho (`--diagadmin`).
	/// </summary>
	public string[] Verbos { get; init; } = [];

	/// <summary>A ordem dos argumentos no `arg` do fio (indices de <see cref="Argumentos"/>). Vazio = a mesma ordem.</summary>
	public int[] OrdemNoFio { get; init; } = [];

	/// <summary>O que separa os pedacos no `arg` do fio.</summary>
	public char Separador { get; init; } = '|';

	/// <summary>O `arg` de um comando SEM argumentos (o `/clearweather` manda `admin_clima "Limpo"`).</summary>
	public string ArgFixo { get; init; } = "";

	/// <summary>
	/// E o comando AUTOMATICO de um verb da lista (o cliente o cria pra todo verb que a tabela nao atende)? O nome dele e o apelido
	/// do verb -- comprido, e muitos comecam igual ("torneio...") --, e no completar ele fica atras dos nomes da tabela.
	/// </summary>
	public bool DoVerb => Fio.Length == 0 && Verbos.Length > 0;

	/// <summary>Todos os nomes pelos quais ele se digita: o nome, os apelidos e os apelidos dos verbs dele (o do "Heal" e o proprio "heal").</summary>
	public IEnumerable<string> Nomes =>
		Apelidos.Prepend(Nome).Concat(Verbos.Select(ComandosDeAdmin.Apelido)).Distinct(StringComparer.OrdinalIgnoreCase);

	/// <summary>A ordem do fio, por extenso.</summary>
	private IEnumerable<int> Ordem => OrdemNoFio.Length > 0 ? OrdemNoFio : Enumerable.Range(0, Argumentos.Length);

	/// <summary>
	/// O `arg` do verbo, montado dos argumentos lidos (um por vaga; vazio o opcional que faltou). SEM NENHUM, o `arg` vai vazio
	/// -- e o que o servidor ja entende como "mostre" ou "em quem usa". Com algum, o opcional que faltou leva o
	/// <see cref="ArgumentoDeComando.Padrao"/> dele, e os vazios do fim nao viajam.
	/// </summary>
	public string ArgDoFio(string[] args)
	{
		if (Argumentos.Length == 0) return ArgFixo;
		if (Array.TrueForAll(args, a => a.Length == 0)) return "";
		List<string> partes = [.. Ordem.Select(i => args[i].Length > 0 ? args[i] : Argumentos[i].Padrao)];
		while (partes.Count > 0 && partes[^1].Length == 0) partes.RemoveAt(partes.Count - 1);
		return string.Join(Separador, partes);
	}

	/// <summary>Este comando atende por este nome? (sem distinguir maiusculas)</summary>
	public bool AtendePor(string nome) => Nomes.Any(n => string.Equals(n, nome, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Um valor possivel de um argumento: o que entra na linha, e o que a sugestao explica dele (o nome de um planeta, por exemplo).</summary>
public readonly record struct ValorDeArgumento(string Valor, string Dica = "");

/// <summary>
/// Uma linha do autocompletar: o que mostrar, a explicacao, e a linha inteira do chat se ela for aceita. Na sugestao de um NOME de
/// comando vem tambem o comando: quem desenha escreve os argumentos dele ao lado, na lingua da tela.
/// </summary>
public readonly record struct Sugestao(string Texto, string Detalhe, string Linha, ComandoDeAdmin? Comando = null);

/// <summary>Por que uma linha digitada nao pode ser mandada.</summary>
public enum ErroDeLinha
{
	Nenhum,
	/// <summary>Falta um argumento obrigatorio (o <see cref="LinhaLida.Detalhe"/> e o nome dele).</summary>
	Falta,
	/// <summary>O comando nao leva argumento e veio texto (o detalhe e o texto).</summary>
	Sobra,
	/// <summary>Um numero que nao e numero (o detalhe e o que veio).</summary>
	NaoENumero,
}

/// <summary>O que o <see cref="ComandosDeAdmin.Ler"/> entendeu de uma linha digitada.</summary>
/// <param name="Comando">Nulo = nenhum comando atende por esse nome.</param>
/// <param name="Args">Um por argumento do comando; vazio o que faltou.</param>
public readonly record struct LinhaLida(ComandoDeAdmin? Comando, string[] Args, ErroDeLinha Erro, string Detalhe);

/// <summary>
/// ============================ OS COMANDOS DE ADMIN DO CHAT (2026-11-26, o pedido 257) ============================
/// O dono: *"permita q adm possa usar os verbs via comandos no chat assim como no minecraft /tp pra teleportar em um jogador,
/// /bring pra puxar alguem pra vc teleportando, basicamente todos os verbs atuais e futuros tendo a opcao de serem comandos no
/// chat, o jogo vai auto completar os comandos com base no q a pessoa ja digitou"*.
///
/// A TABELA MORA NO CORE porque os dois lados a leem: o cliente traduz a linha digitada e completa o que falta, e o servidor
/// escreve o aviso que SO os outros admins leem (`GameServer.Admin.cs`) com o nome do comando em vez do `cmd` cru do fio.
///
/// TODO COMANDO DE ADMIN DO SERVIDOR TEM UMA LINHA AQUI -- a bancada `--comandosteste` le o `switch` do `VerboDeAdmin` e reprova
/// o comando que ficou sem linha. O VERB DA LISTA que nenhuma linha atende (um futuro, ou um de argumento fixo como "Bills:
/// Estado") vira comando sozinho no cliente, pelo <see cref="Apelido"/> do nome dele: e o "atuais e futuros" do pedido.
///
/// A GRAMATICA: os pedacos vem na ordem dos <see cref="ComandoDeAdmin.Argumentos"/>, separados por espaco; aspas juntam um pedaco com
/// espaco; o ULTIMO leva o resto da linha. O jogador OBRIGATORIO vem primeiro e o OPCIONAL por ultimo; o numero opcional pode ser
/// pulado ("/milestone Goku" e um marco pro Goku, e nao "Goku" marcos). O comando sem argumento RECUSA texto sobrando: o
/// "/destroyplanet Namek" de quem esta na Terra nao explode a Terra.
/// =================================================================================================================
/// </summary>
public static class ComandosDeAdmin
{
	/// <summary>No lugar de um jogador: quem digita (em portugues e em ingles). Vale so quando ninguem online se chama assim (o cliente confere).</summary>
	public static readonly string[] Eu = ["eu", "me"];

	/// <summary>No lugar de um jogador: quem esta MARCADO (o duplo clique) -- e o jeito de apontar um NPC, que nao tem nome unico.</summary>
	public static readonly string[] Alvo = ["alvo", "target"];

	public static IReadOnlyList<ComandoDeAdmin> Todos { get; } = Tabela();

	/// <summary>O comando que atende por este nome (sem a barra), ou nulo.</summary>
	public static ComandoDeAdmin? Achar(string nome, IEnumerable<ComandoDeAdmin>? entre = null)
	{
		foreach (ComandoDeAdmin c in entre ?? Todos)
			if (c.AtendePor(nome)) return c;
		return null;
	}

	/// <summary>
	/// O comando que manda este `cmd` pelo fio -- pro aviso dos admins. Com duas linhas no mesmo `cmd` (o `/weather` e o
	/// `/clearweather` mandam `admin_clima`), ganha a SEM argumento cujo argumento fixo e igual ao que chegou; senao, a que leva
	/// argumentos.
	/// </summary>
	public static ComandoDeAdmin? DoFio(string fio, string arg)
	{
		ComandoDeAdmin? comArgumentos = null;
		foreach (ComandoDeAdmin c in Todos)
		{
			if (c.Fio != fio) continue;
			if (c.Argumentos.Length == 0)
			{
				if (c.ArgFixo == arg) return c;
			}
			else comArgumentos ??= c;
		}
		return comArgumentos;
	}

	/// <summary>
	/// ESTE `cmd` E DE ADMIN E MORA FORA DO FUNIL `admin_`? (os `trn_*` de admin e o `sdb_reset`, que conferem o admin por conta
	/// propria.) O servidor pergunta aqui pra deixar neles o mesmo rastro dos outros -- e o que entrar na tabela amanha ja sai certo.
	/// </summary>
	public static bool ForaDoFunil(string fio) => !fio.StartsWith("admin_", StringComparison.Ordinal) && Todos.Any(c => c.Fio == fio);

	/// <summary>
	/// O APELIDO DE UM VERB DA LISTA: o nome dele so com letras e numeros, em minusculas ("Go To Target" -> "gototarget",
	/// "Torneio: Forcar Terra" -> "torneioforcarterra"). E por ele que todo verb -- os de hoje e os que vierem -- se digita.
	/// </summary>
	public static string Apelido(string nomeDoVerb)
	{
		var s = new System.Text.StringBuilder(nomeDoVerb.Length);
		foreach (char c in nomeDoVerb.Normalize(System.Text.NormalizationForm.FormD))
			if (char.IsAsciiLetterOrDigit(c)) s.Append(char.ToLowerInvariant(c));
		return s.ToString();
	}

	// =====================================================================
	// LER A LINHA
	// =====================================================================
	/// <summary>A linha e um comando? (comeca com a barra e tem um nome depois dela)</summary>
	public static bool EhComando(string linha) => linha.Length > 1 && linha[0] == '/' && !char.IsWhiteSpace(linha[1]);

	/// <summary>"/tp  Son Goku" -> ("tp", "Son Goku"): o nome e o resto, como vieram (o resto sem os espacos da frente).</summary>
	public static (string Nome, string Resto) Cabeca(string linha)
	{
		int esp = linha.IndexOf(' ');
		return esp < 0 ? (linha[1..], "") : (linha[1..esp], linha[(esp + 1)..].TrimStart());
	}

	/// <summary>
	/// O PEDACO QUE COMECA EM <paramref name="i"/> (ja sem os espacos da frente): ate o proximo espaco; entre aspas, ate a aspa
	/// que fecha; e, se for o ULTIMO do comando, o resto da linha inteiro.
	/// </summary>
	private static int FimDoPedaco(string resto, int i, bool ultimo)
	{
		if (ultimo) return resto.Length;
		if (resto[i] == '"')
		{
			int fecha = resto.IndexOf('"', i + 1);
			return fecha < 0 ? resto.Length : fecha + 1;
		}
		int fim = resto.IndexOf(' ', i);
		return fim < 0 ? resto.Length : fim;
	}

	/// <summary>Sem as aspas que juntavam o pedaco. O texto LIVRE do fim da linha fica como veio: as aspas dele sao dele.</summary>
	private static string Limpo(string pedaco, ArgumentoDeComando a, bool ultimo)
	{
		string p = pedaco.Trim();
		if (ultimo && a.Tipo == TipoDeArgumento.Texto) return p;
		return p.Length >= 2 && p[0] == '"' && p[^1] == '"' ? p[1..^1] : p.TrimStart('"');
	}

	/// <summary>
	/// O NUMERO COMO ELE VIAJA: a virgula decimal vira ponto ("0,5" -> "0.5"). Os comandos do servidor leem numero com ponto (cultura
	/// invariante), e a maioria ignorava calada o que nao lia: o "/weather Nevasca 0,5" forcava a nevasca a 100%.
	/// </summary>
	private static string NoFio(string numero) =>
		numero.Count(c => c == ',') == 1 && !numero.Contains('.') ? numero.Replace(',', '.') : numero;

	/// <summary>Parece numero? Digitos com ponto ou virgula, sinal e expoente -- quem confere o valor e o servidor, cada comando do seu jeito.</summary>
	public static bool PareceNumero(string texto) =>
		System.Text.RegularExpressions.Regex.IsMatch(texto, @"^[+-]?(\d[\d.,]*|[.,]\d+)([eE][+-]?\d+)?$");

	/// <summary>
	/// A LINHA DIGITADA, ENTENDIDA: o comando, um argumento por vaga, e o que impede de mandar. O NUMERO OPCIONAL que nao veio
	/// como numero e PULADO (a vaga fica vazia e o texto vai pro argumento seguinte).
	/// </summary>
	public static LinhaLida Ler(string linha, IEnumerable<ComandoDeAdmin>? entre = null)
	{
		(string nome, string resto) = Cabeca(linha);
		ComandoDeAdmin? c = Achar(nome, entre);
		if (c == null) return new LinhaLida(null, [], ErroDeLinha.Nenhum, "");

		int n = c.Argumentos.Length;
		string[] args = new string[n];
		Array.Fill(args, "");
		if (n == 0)
			return resto.Trim().Length > 0 ? new LinhaLida(c, args, ErroDeLinha.Sobra, resto.Trim()) : new LinhaLida(c, args, ErroDeLinha.Nenhum, "");

		int i = 0;
		for (int a = 0; a < n; a++)
		{
			while (i < resto.Length && resto[i] == ' ') i++;
			if (i >= resto.Length) break;
			ArgumentoDeComando arg = c.Argumentos[a];
			int fim = FimDoPedaco(resto, i, ultimo: a == n - 1);
			string pedaco = Limpo(resto[i..fim], arg, ultimo: a == n - 1);
			if (arg.Tipo == TipoDeArgumento.Numero && !PareceNumero(pedaco))
			{
				if (arg.Opcional && a < n - 1) continue;   // pulado: o mesmo texto e do argumento seguinte
				return new LinhaLida(c, args, ErroDeLinha.NaoENumero, pedaco);
			}
			args[a] = arg.Tipo == TipoDeArgumento.Numero ? NoFio(pedaco) : pedaco;
			i = fim;
		}

		for (int a = 0; a < n; a++)
			if (args[a].Length == 0 && !c.Argumentos[a].Opcional) return new LinhaLida(c, args, ErroDeLinha.Falta, c.Argumentos[a].Nome);
		return new LinhaLida(c, args, ErroDeLinha.Nenhum, "");
	}

	// =====================================================================
	// COMPLETAR
	// =====================================================================
	/// <summary>
	/// O QUE SUGERIR PRA ESTA LINHA (o cursor no fim dela). Sem espaco depois do nome, completa o NOME do comando; depois do
	/// nome, completa o ARGUMENTO em que se esta, com os valores que o cliente der pra ele.
	/// </summary>
	/// <param name="valores">Os valores possiveis de um argumento (os jogadores online, os climas...). Quem sabe e o cliente.</param>
	public static List<Sugestao> Sugerir(string linha, IEnumerable<ComandoDeAdmin> comandos,
										 Func<ArgumentoDeComando, IEnumerable<ValorDeArgumento>> valores, int max = 8)
	{
		var sugestoes = new List<Sugestao>();
		if (linha.Length == 0 || linha[0] != '/') return sugestoes;

		int esp = linha.IndexOf(' ');
		if (esp < 0)
		{
			// TRES FILAS, nesta ordem: o NOME que comeca com o digitado; o APELIDO que comeca (so quando o nome nao casou -- os
			// apelidos sao muitos, um por verb da lista, e na frente esconderiam os nomes), e com ele o comando automatico de um
			// verb; e, com tres letras ou mais, o que so CONTEM o digitado (com duas, "/tp" traria o "/abortplanet").
			string digitado = linha[1..];
			var filas = new List<Sugestao>[] { [], [], [] };
			foreach (ComandoDeAdmin c in comandos)
			{
				string? casou = null;
				int fila = -1;
				if (!c.DoVerb && c.Nome.StartsWith(digitado, StringComparison.OrdinalIgnoreCase)) { casou = c.Nome; fila = 0; }
				else if (c.Nomes.FirstOrDefault(a => a.StartsWith(digitado, StringComparison.OrdinalIgnoreCase)) is { } apelido) { casou = apelido; fila = 1; }
				else if (digitado.Length >= 3)
				{
					casou = c.Nomes.FirstOrDefault(n => n.Contains(digitado, StringComparison.OrdinalIgnoreCase));
					fila = 2;
				}
				if (casou == null) continue;
				filas[fila].Add(new Sugestao("/" + casou, c.Descricao, "/" + casou + (c.Argumentos.Length > 0 ? " " : ""), c));
			}
			foreach (List<Sugestao> fila in filas)
			{
				fila.Sort((a, b) => string.CompareOrdinal(a.Linha, b.Linha));
				sugestoes.AddRange(fila);
			}
			if (sugestoes.Count > max) sugestoes.RemoveRange(max, sugestoes.Count - max);
			return sugestoes;
		}

		ComandoDeAdmin? cmd = Achar(linha[1..esp], comandos);
		if (cmd == null || cmd.Argumentos.Length == 0) return sugestoes;

		// EM QUE ARGUMENTO SE ESTA: anda pelos pedacos como o `Ler` anda (o numero opcional que nao e numero e pulado), e para no
		// pedaco que encosta no fim da linha -- ou numa vaga nova, se a linha acaba em espaco depois de um pedaco fechado.
		int n = cmd.Argumentos.Length;
		int i = esp + 1, qual = 0, inicio = linha.Length;
		string parcial = "";
		for (int a = 0; a < n; a++)
		{
			while (i < linha.Length && linha[i] == ' ') i++;
			qual = a;
			if (i >= linha.Length) { inicio = linha.Length; parcial = ""; break; }
			ArgumentoDeComando arg = cmd.Argumentos[a];
			int fim = FimDoPedaco(linha, i, ultimo: a == n - 1);
			string pedaco = linha[i..fim];
			bool aberto = fim >= linha.Length && !(pedaco.Length > 1 && pedaco[0] == '"' && pedaco[^1] == '"' && a < n - 1);
			if (aberto)
			{
				// o pedaco em que se esta escrevendo
				if (arg.Tipo == TipoDeArgumento.Numero && arg.Opcional && a < n - 1 && !PareceNumero(pedaco.Trim('"'))) continue;
				inicio = i;
				parcial = pedaco.TrimStart('"');
				break;
			}
			if (arg.Tipo == TipoDeArgumento.Numero && arg.Opcional && a < n - 1 && !PareceNumero(Limpo(pedaco, arg, false))) continue;
			i = fim;
		}

		// O NUMERO OPCIONAL AINDA VAZIO nao tem o que sugerir: sugere-se o argumento SEGUINTE (em "/milestone " quase sempre vem o jogador)
		if (parcial.Length == 0 && qual < n - 1 && cmd.Argumentos[qual] is { Tipo: TipoDeArgumento.Numero, Opcional: true }) qual++;
		ArgumentoDeComando onde = cmd.Argumentos[qual];
		bool ultimo = qual == n - 1;
		// a vaga nova depois de um pedaco fechado por aspas, sem espaco digitado ainda: o espaco vai junto
		string antes = linha[..inicio] + (inicio == linha.Length && !linha.EndsWith(' ') ? " " : "");
		var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var noComeco = new List<ValorDeArgumento>();
		var noMeio = new List<ValorDeArgumento>();
		foreach (ValorDeArgumento v in valores(onde))
		{
			if (v.Valor.Length == 0) continue;
			bool comeca = v.Valor.StartsWith(parcial, StringComparison.OrdinalIgnoreCase);
			if (!comeca && !v.Valor.Contains(parcial, StringComparison.OrdinalIgnoreCase) && !v.Dica.Contains(parcial, StringComparison.OrdinalIgnoreCase)) continue;
			// O REPETIDO SAI DEPOIS DE CASAR: de dois jogadores com o mesmo nome, um na Terra e um em Namek, o "/tp nam" mostra o de Namek
			if (!vistos.Add(v.Valor)) continue;
			(comeca ? noComeco : noMeio).Add(v);
		}
		foreach (ValorDeArgumento v in noComeco.Concat(noMeio))
		{
			if (sugestoes.Count >= max) break;
			string escrito = !ultimo && v.Valor.Contains(' ') ? "\"" + v.Valor + "\"" : v.Valor;
			sugestoes.Add(new Sugestao(v.Valor, v.Dica, antes + escrito + (ultimo ? "" : " ")));
		}
		return sugestoes;
	}

	// =====================================================================
	// O AVISO DOS ADMINS
	// =====================================================================
	/// <summary>
	/// COMO O COMANDO APARECE NO AVISO QUE OS OUTROS ADMINS LEEM: "/tp Maria" em vez de "admin_ir [12]", com os pedacos na ordem
	/// em que se digitam e o id do jogador trocado pelo nome (o painel manda o id do alvo marcado; 0 e quem usou). O `cmd` que a
	/// tabela nao conhece sai SEM o argumento: nao se sabe o que ele carrega (o codigo da limpeza total, por exemplo).
	/// </summary>
	/// <param name="nomeDoId">O nome do corpo deste id, ou nulo se ele nao esta online.</param>
	public static string Mostrar(string fio, string arg, Func<int, string?> nomeDoId)
	{
		ComandoDeAdmin? c = DoFio(fio, arg);
		if (c == null) return fio;
		if (c.Argumentos.Length == 0 || arg.Length == 0) return "/" + c.Nome;

		int[] ordem = c.OrdemNoFio.Length > 0 ? c.OrdemNoFio : [.. Enumerable.Range(0, c.Argumentos.Length)];
		string[] partes = arg.Split(c.Separador, ordem.Length);
		string[] args = new string[c.Argumentos.Length];
		Array.Fill(args, "");
		for (int k = 0; k < partes.Length; k++) args[ordem[k]] = partes[k].Trim();

		var texto = new System.Text.StringBuilder("/" + c.Nome);
		for (int a = 0; a < args.Length; a++)
		{
			if (args[a].Length == 0) continue;
			string pedaco = args[a];
			// (no jogador-ou-conta o numero que nao e id de ninguem fica como veio: pode ser o nome de uma conta)
			if (c.Argumentos[a].Tipo is TipoDeArgumento.Jogador or TipoDeArgumento.JogadorOuConta && int.TryParse(pedaco, out int id))
				pedaco = nomeDoId(id) ?? (c.Argumentos[a].Tipo == TipoDeArgumento.Jogador ? "#" + pedaco : pedaco);
			texto.Append(' ').Append(pedaco);
		}
		return texto.ToString();
	}

	// =====================================================================
	// A TABELA
	// =====================================================================
	private static ArgumentoDeComando Jog(bool opcional = false) =>
		new("jogador", TipoDeArgumento.Jogador, opcional) { Padrao = opcional ? "0" : "" };
	private static ArgumentoDeComando Arg(string nome, TipoDeArgumento tipo, bool opcional = false, string padrao = "") =>
		new(nome, tipo, opcional) { Padrao = padrao };
	private static ArgumentoDeComando Op(string nome, bool opcional, params string[] opcoes) =>
		new(nome, TipoDeArgumento.Opcao, opcional) { Opcoes = opcoes };

	/// <summary>Um comando sobre UM jogador: o `arg` do fio e so ele.</summary>
	private static ComandoDeAdmin NoJogador(string nome, string fio, string descricao, bool opcional, string verb, params string[] apelidos) =>
		new(nome, fio, descricao) { Argumentos = [Jog(opcional)], Apelidos = apelidos, Verbos = verb.Length > 0 ? [verb] : [] };

	/// <summary>Um comando sem argumento.</summary>
	private static ComandoDeAdmin Seco(string nome, string fio, string descricao, string verb, params string[] apelidos) =>
		new(nome, fio, descricao) { Apelidos = apelidos, Verbos = verb.Length > 0 ? [verb] : [] };

	private static List<ComandoDeAdmin> Tabela() =>
	[
		// ---------------------------------------------------------------- sobre um jogador
		NoJogador("tp", "admin_ir", "Vai até um jogador.", false, "Go To Target", "ir", "goto"),
		NoJogador("bring", "admin_trazer", "Traz um jogador até você.", false, "Bring Target", "trazer", "summon"),
		NoJogador("heal", "admin_curar", "Cura um jogador por completo, sem reviver (sem nome: você).", true, "Heal", "curar"),
		NoJogador("revive", "admin_reviver", "Põe um jogador de pé, mesmo morto (sem nome: você).", true, "Revive Target", "reviver"),
		NoJogador("ko", "admin_kb", "Põe um jogador no chão.", false, "Knock Out Target", "nocautear"),
		NoJogador("kill", "admin_matar", "Mata um jogador. Ele renasce pelo caminho normal.", false, "Kill Target", "matar"),
		NoJogador("sendspawn", "admin_spawn_alvo", "Manda um jogador de volta ao ponto de partida.", false, "Send Target To Spawn"),
		// (2026-12-09, os pedidos 337 e 338) a prisao da Patrulha Galactica: soltar e mudar a pena -- ver `Server/GameServer.PatrulhaGalactica.cs`
		NoJogador("release", "admin_soltar_preso", "Tira um jogador da prisão da Patrulha Galáctica agora (online ou não).", false, "", "soltar"),
		new("prisontime", "admin_pena_do_preso", "A pena de um preso da Patrulha Galáctica, em minutos contados de agora (0 solta). "
			+ "Sem minutos, mostra quanto falta.")
		{
			Argumentos = [Jog(), Arg("minutos", TipoDeArgumento.Numero, opcional: true)],
			Apelidos = ["pena"],
		},
		Seco("spawn", "admin_spawn", "Volta você ao seu ponto de partida.", "Goto Spawn"),
		NoJogador("assess", "admin_ficha", "A ficha completa de um jogador, sem sigilo (sem nome: a sua).", true, "Assess Target", "ficha"),
		NoJogador("boot", "admin_expulsar", "Desconecta um jogador. Ele pode voltar.", false, "Boot Target", "kick", "expulsar"),
		new("mute", "admin_calar", "Cala (ou descala) a conta de um jogador -- online, ou pelo nome da conta.")
		{
			Argumentos = [Arg("jogador ou conta", TipoDeArgumento.JogadorOuConta)],
			Apelidos = ["calar"],
			Verbos = ["Mute Target"],
		},
		new("milestone", "admin_marco", "Dá marcos de habilidade a um jogador (sem número: um; sem nome: você).")
		{
			Argumentos = [Arg("quantos", TipoDeArgumento.Numero, opcional: true, padrao: "1"), Jog(opcional: true)],
			OrdemNoFio = [1, 0],
			Apelidos = ["marco"],
			Verbos = ["Give Milestone"],
		},
		NoJogador("master", "admin_dominar", "Põe em 100% a maestria da forma em que o jogador está agora (sem nome: você).", true,
			"Master Current Form", "dominar"),
		new("form", "admin_forma", "Força uma transformação, sem cobrar requisito (\"base\" volta ao normal; sem nada, lista as formas).")
		{
			Argumentos = [Arg("forma", TipoDeArgumento.Forma, opcional: true), Jog(opcional: true)],
			OrdemNoFio = [1, 0],
			Apelidos = ["forma"],
		},
		NoJogador("unlockki", "admin_liberar_ki", "Libera as skills de Ki de um jogador (sem nome: você).", true, "", "liberarki"),
		NoJogador("godki", "admin_godki", "Desperta o ki divino de um jogador, sem cobrar o BP (sem nome: o seu).", true, "Awaken God Ki"),
		new("giveskill", "admin_skill_dar", "Dá uma skill a um jogador.")
		{
			Argumentos = [Jog(), Arg("skill", TipoDeArgumento.Skill)],
			Apelidos = ["darskill"],
		},
		new("takeskill", "admin_skill_tirar", "Tira uma skill de um jogador.")
		{
			Argumentos = [Jog(), Arg("skill", TipoDeArgumento.Skill)],
			Apelidos = ["tirarskill"],
		},
		new("giverank", "admin_cargo_dar", "Põe um jogador num cargo, sem cobrar requisito.")
		{
			Argumentos = [Jog(), Arg("cargo", TipoDeArgumento.Cargo)],
			Apelidos = ["darcargo"],
		},
		new("takerank", "admin_cargo_tirar", "Esvazia um cargo (nos de mais de uma vaga, a primeira ocupada).")
		{
			Argumentos = [Arg("cargo", TipoDeArgumento.Cargo)],
			Apelidos = ["tirarcargo"],
		},
		new("takerankfrom", "admin_cargo_tirar_de", "Tira o cargo DESTE jogador (pros cargos de mais de uma vaga).")
		{
			Argumentos = [Jog(), Arg("cargo", TipoDeArgumento.Cargo)],
			Apelidos = ["tirarcargode"],
		},
		// (2026-11-26, o pedido 259) a explicacao diz ao admin o que o jogador ve: a mensagem chega como "[aviso] texto", sem o nome dele
		new("pm", "admin_pm", "Manda um aviso particular a um jogador, sem dizer quem mandou.")
		{
			Argumentos = [Jog(), Arg("mensagem", TipoDeArgumento.Texto)],
		},
		NoJogador("releasechamber", "admin_sala_soltar", "Destranca a Sala do Tempo pra um jogador preso lá.", false, "Release From Time Chamber"),
		NoJogador("villain", "admin_vilao", "Liga ou desliga o bit de vilão de um jogador (sem nome: o seu).", true, "Villain (target)", "vilao"),
		NoJogador("enroll", "trn_inscrever", "Inscreve um jogador no torneio aberto.", false, "Torneio: Inscrever Alvo", "inscrever"),

		// ---------------------------------------------------------------- no mundo
		Seco("healall", "admin_curar_todos", "Restaura todo mundo do servidor: vida, membros e Ki.", "Heal Everyone", "curartodos"),
		Seco("koall", "admin_kb_todos", "Põe no chão todo mundo da SUA zona. Você fica de pé.", "Knock Out Everyone Here"),
		Seco("bringall", "admin_trazer_todos", "Traz todo mundo do servidor pra onde você está.", "Bring Everyone", "trazertodos"),
		new("milestoneall", "admin_marco_todos", "Dá marcos de habilidade a cada jogador do servidor (sem número: um).")
		{
			Argumentos = [Arg("quantos", TipoDeArgumento.Numero, opcional: true)],
			Verbos = ["Give Milestone to Everyone"],
		},
		Seco("unmuteall", "admin_descalar", "Devolve a fala a todo mundo que estava calado.", "Unmute All"),
		Seco("restorescenery", "admin_consertar_cenario", "Refaz as paredes e o chão que os golpes derrubaram nesta zona.", "Restore Scenery"),
		Seco("save", "admin_salvar", "Grava agora todos os personagens, o mundo e os cargos.", "Save All", "salvar"),
		new("announce", "admin_anunciar", "Manda um aviso a todo o servidor.")
		{
			Argumentos = [Arg("aviso", TipoDeArgumento.Texto)],
			Apelidos = ["anunciar"],
		},
		new("racemode", "admin_modo_racas", "A raça dos personagens novos: escolhida (padrao) ou sorteada (aleatorio). Sem nada, mostra.")
		{
			Argumentos = [Op("modo", true, "padrao", "aleatorio")],
		},
		new("ballmode", "admin_esferas_jogador", "As Esferas do Dragão por jogador (ligar) ou um set no servidor (desligar). Sem nada, mostra.")
		{
			Argumentos = [Op("modo", true, "ligar", "desligar")],
		},
		new("costs", "admin_custos_alem", "Os custos do Outro Mundo. Sem nada, mostra; com a chave e o valor, muda.")
		{
			Argumentos = [Op("qual", true, "revive", "hakai", "passe", "dias"), Arg("valor", TipoDeArgumento.Numero, opcional: true)],
			Separador = ' ',
		},
		// (2026-12-06, o pedido 300) a porcentagem dos ganhos ate a derrota do Vegeta -- ver `Server/GameServer.GanhoDaSaga.cs`
		new("sagagain", "admin_ganho_da_saga", "Os ganhos de poder até a derrota do Vegeta na Terra, em % (de 0,01 a 100). Sem nada, mostra.")
		{
			Argumentos = [Arg("porcento", TipoDeArgumento.Numero, opcional: true)],
		},
		// (2026-12-08, o pedido 323) o BP inicial de raca e classe -- ver `Server/GameServer.BpInicial.cs`
		new("bpinicial", "admin_bp_inicial", "O BP inicial de raça e classe: 1 liga, 0 desliga (desligado, todo personagem novo nasce "
			+ "com 10 de BP). Sem nada, mostra.")
		{
			Argumentos = [Op("valor", true, "1", "0")],
		},
		// (2026-12-11, o pedido 369) o proximo mundo: o que a proxima limpeza total faz -- ver `Server/GameServer.Limpeza.cs`
		new("nextworld", "admin_proximo_mundo", "O próximo mundo: o que a próxima limpeza total faz. campeao 1|0 (campeão do wipe), bp e aleatorias "
			+ "1|0|- (o BP inicial e as raças aleatórias; - = como hoje), vegeta 1|0 (0 = sem o Planeta Vegeta, com a saga do Freeza nele "
			+ "já pulada). Sem nada, mostra.")
		{
			Argumentos = [Op("qual", true, "campeao", "bp", "aleatorias", "vegeta"), Op("valor", true, "1", "0", "-")],
			Separador = ' ',
			Apelidos = ["proximomundo"],
		},
		new("weather", "admin_clima", "Força um clima neste planeta por 20 min (a força vai de 0.05 a 1).")
		{
			Argumentos = [Arg("clima", TipoDeArgumento.Clima), Arg("forca", TipoDeArgumento.Numero, opcional: true)],
			Apelidos = ["clima"],
		},
		new("clearweather", "admin_clima", "Limpa o céu deste planeta por 20 min.") { ArgFixo = "Limpo", Verbos = ["Clear Weather"] },
		Seco("releaseweather", "admin_clima_natural", "Solta o céu: o clima volta ao sorteio do relógio do mundo.", "Release Weather"),
		Seco("weatherreport", "admin_clima_ficha", "O céu daqui agora: o que cai, com que força, e o que pode cair.", "Weather Report"),
		Seco("fullmoon", "admin_lua_cheia", "Adianta o céu até a próxima noite de lua cheia.", "", "luacheia"),
		Seco("noon", "admin_meio_dia", "Adianta o céu até o próximo meio-dia.", "", "meiodia"),
		Seco("hellvillain", "admin_inferno", "Faz um vilão de saga já derrotado escapar no Inferno agora.", "Summon Hell Villain"),
		Seco("champion", "admin_campeao", "Faz o campeão do mundo anterior despertar na Terra agora.", "Summon Wipe Champion"),
		Seco("sagas", "admin_sagas", "Lista as sagas e em que pé cada uma está.", ""),
		new("sagareset", "admin_saga_resetar", "Tira os chefes de uma saga e confere o marco de novo.") { Argumentos = [Arg("saga", TipoDeArgumento.Saga)] },
		new("saganow", "admin_saga_agora", "Faz os chefes de uma saga chegarem agora.") { Argumentos = [Arg("saga", TipoDeArgumento.Saga)] },
		new("sagaskip", "admin_saga_pular", "Fecha uma saga como vencida.") { Argumentos = [Arg("saga", TipoDeArgumento.Saga)] },
		Seco("killplanet", "admin_morte_lenta", "Acende o pavio lento DESTE planeta: 20 minutos, e no fim ele explode.", "Kill This Planet (slow)"),
		Seco("destroyplanet", "admin_destruir_planeta", "Destrói ESTE planeta em cinco minutos.", "Destroy This Planet"),
		Seco("abortplanet", "admin_abortar_morte", "Apaga o pavio deste planeta antes do fim.", "Abort Planet Death"),
		new("restoreplanet", "admin_restaurar_planeta", "Tira um planeta da lista de mortos (sem nome: este, ou o que está sob você).")
		{
			Argumentos = [Arg("planeta", TipoDeArgumento.PlanetaMorto, opcional: true)],
			Verbos = ["Restore Planet"],
		},
		new("bills", "admin_bills", "A história do Bills: estado, avancar, casa, aclimatar ou reiniciar (sem nada: o estado).")
		{
			Argumentos = [Op("acao", true, "estado", "avancar", "casa", "aclimatar", "reiniciar")],
		},
		new("tournament", "trn_iniciar", "Abre agora um torneio: o da Terra (sem nada), ou o do Outro Mundo (alem).")
		{
			Argumentos = [Op("qual", true, "terra", "alem")],
			Apelidos = ["torneio"],
		},
		Seco("tournamentskip", "trn_avancar", "Pula a espera da fase de agora do torneio.", "Torneio: Pular Espera"),
		Seco("tournamentcancel", "trn_cancelar", "Cancela o torneio em andamento.", "Torneio: Cancelar"),
		new("tournamentschedule", "trn_agenda", "A agenda dos torneios. Com o torneio e os minutos, marca o próximo.")
		{
			Argumentos = [Op("qual", true, "terra", "alem"), Arg("minutos", TipoDeArgumento.Numero, opcional: true)],
			Separador = ' ',
		},
		Seco("resetsuperballs", "sdb_reset", "Espalha de novo as sete Super Esferas do Dragão.", ""),

		// ---------------------------------------------------------------- saber e ir
		Seco("who", "admin_quem", "Quem está no mundo, com a zona de cada um.", "Who (admin)", "quem"),
		Seco("assessall", "admin_fichas", "Todo mundo do servidor, do mais forte pro mais fraco.", "Assess All"),
		Seco("races", "admin_racas", "Quantos de cada raça estão jogando agora.", "Races"),
		Seco("ips", "admin_ips", "De que endereço cada um está conectado.", "IPs"),
		Seco("galaxy", "admin_galaxia", "A seed do universo, as zonas com gente e os planetas por perto.", "Galaxy Status"),
		Seco("star", "admin_estrela", "No espaço: salta pro centro da estrela mais próxima.", "Ir Para A Estrela"),
		Seco("divineworld", "admin_mundo_divino", "No espaço: salta pra órbita de um mundo de atmosfera divina.", "Ir Para O Mundo Divino"),
		new("timechamber", "admin_sala_do_tempo", "Lista os mundos com Sala do Tempo e, do espaço, salta pro mais próximo.")
		{
			Argumentos = [Arg("dilatacao", TipoDeArgumento.Numero, opcional: true)],
			Verbos = ["Ir Para A Sala Do Tempo"],
		},
		Seco("invisible", "admin_invisivel", "Some da vista de todo mundo (e volta).", "Toggle Invisible", "vanish"),

		// ---------------------------------------------------------------- contas
		new("promote", "admin_promover", "Faz de uma conta administradora.") { Argumentos = [Arg("conta", TipoDeArgumento.Conta)], Apelidos = ["promover"] },
		new("demote", "admin_rebaixar", "Tira os poderes de administrador de uma conta.") { Argumentos = [Arg("conta", TipoDeArgumento.Conta)], Apelidos = ["rebaixar"] },
		new("ban", "admin_banir", "Bane uma conta e derruba quem a estiver usando.") { Argumentos = [Arg("conta", TipoDeArgumento.Conta)], Apelidos = ["banir"] },
		new("pardon", "admin_perdoar", "Tira o banimento de uma conta.") { Argumentos = [Arg("conta", TipoDeArgumento.Conta)], Apelidos = ["perdoar", "unban"] },
		new("rareclass", "admin_classe_rara", "Liga ou desliga: o próximo personagem novo desta conta nasce com a classe mais rara.")
		{
			Argumentos = [Arg("conta", TipoDeArgumento.Conta)],
		},

		// ---------------------------------------------------------------- as ferramentas de teste (`Server/GameServer.AdminFerramentas.cs`)
		// O dono: "faca todas as opcoes de debug q sao bons ao qual adms tenham pra testar tudo do jogo e editar oq quiser". Os nomes
		// nao comecam com "t" de proposito: "/t" ja traz oito comandos (o teto das sugestoes), e os novos empurrariam os de sempre.
		new("get", "admin_ver", "Lê um campo da ficha de um jogador (sem nome: a sua).")
		{
			Argumentos = [Arg("campo", TipoDeArgumento.Campo), Jog(opcional: true)],
			OrdemNoFio = [1, 0],
			Apelidos = ["ver"],
		},
		new("set", "admin_por", "Escreve um campo da ficha de um jogador (sem nome: a sua).")
		{
			Argumentos = [Arg("campo", TipoDeArgumento.CampoEditavel), Arg("valor", TipoDeArgumento.Texto), Jog(opcional: true)],
			OrdemNoFio = [2, 0, 1],
			Apelidos = ["edit", "editar"],
		},
		new("bp", "admin_bp", "Põe o BP de base de um jogador neste valor (sem nome: o seu).")
		{
			Argumentos = [Arg("valor", TipoDeArgumento.Numero), Jog(opcional: true)],
			OrdemNoFio = [1, 0],
		},
		new("bprecord", "admin_topbp", "O maior BP do servidor, a régua das escalas de ganho (recalcular o refaz pelos jogadores de agora).")
		{
			Argumentos = [Op("acao", true, "recalcular")],
			Apelidos = ["topbp"],
		},
		new("zeni", "admin_zeni", "Dá zeni a um jogador (número negativo tira; sem nome: você).")
		{
			Argumentos = [Arg("quanto", TipoDeArgumento.Numero), Jog(opcional: true)],
			OrdemNoFio = [1, 0],
			Apelidos = ["money"],
		},
		new("giveitem", "admin_item_dar", "Põe um item na mochila de um jogador (sem número: um; sem nome: a sua).")
		{
			Argumentos = [Arg("item", TipoDeArgumento.Item), Arg("quantos", TipoDeArgumento.Numero, opcional: true, padrao: "1"), Jog(opcional: true)],
			OrdemNoFio = [2, 0, 1],
			Apelidos = ["give", "daritem"],
		},
		new("removeitem", "admin_item_tirar", "Tira um item da mochila de um jogador (sem número: um; sem nome: a sua).")
		{
			Argumentos = [Arg("item", TipoDeArgumento.Item), Arg("quantos", TipoDeArgumento.Numero, opcional: true, padrao: "1"), Jog(opcional: true)],
			OrdemNoFio = [2, 0, 1],
			Apelidos = ["take", "takeitem", "tiraritem"],
		},
		new("planet", "admin_planeta", "Leva um jogador ao ponto de chegada de um planeta (sem nome: você).")
		{
			Argumentos = [Arg("lugar", TipoDeArgumento.Lugar), Jog(opcional: true)],
			OrdemNoFio = [1, 0],
			Apelidos = ["planeta"],
		},
		new("pos", "admin_tile", "Leva você a um tile desta zona.")
		{
			Argumentos = [Arg("x", TipoDeArgumento.Numero), Arg("y", TipoDeArgumento.Numero)],
			Separador = ' ',
			Apelidos = ["tile"],
		},
		NoJogador("god", "admin_deus", "Liga ou desliga o modo deus de um jogador: nada o fere, e o Ki e o vigor não acabam (sem nome: o seu).", true,
			"God Mode", "deus"),
		new("npc", "admin_npc", "Cria NPCs ao seu lado (sem número: um; sem nada: lista os moldes).")
		{
			Argumentos = [Arg("molde", TipoDeArgumento.Molde, opcional: true), Arg("quantos", TipoDeArgumento.Numero, opcional: true)],
			Apelidos = ["spawnnpc", "criarnpc"],
		},
		new("delnpc", "admin_npc_apagar", "Apaga um NPC criado pelo /npc (marque-o e use alvo).")
		{
			Argumentos = [Arg("npc", TipoDeArgumento.Jogador)],
			Apelidos = ["apagarnpc"],
			Verbos = ["Delete Target NPC"],
		},
		Seco("delnpcs", "admin_npcs_apagar", "Apaga todos os NPCs criados pelo /npc.", "Delete Admin NPCs", "apagarnpcs"),
		new("settime", "admin_hora", "Adianta o céu até esta hora (0 a 24) deste planeta.")
		{
			Argumentos = [Arg("hora", TipoDeArgumento.Numero)],
			Apelidos = ["time", "hora"],
		},
		Seco("reviveall", "admin_reviver_todos", "Põe de pé todo jogador morto do servidor.", "Revive Everyone", "revivertodos"),
	];
}
