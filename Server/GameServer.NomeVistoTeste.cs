using System.Text;
using System.Text.RegularExpressions;
using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Magic;
using Jandirus.Core.Npc;
using Jandirus.Core.Races;
using Jandirus.Core.Ranks;
using Jandirus.Core.Skills;
using Jandirus.Core.Social;
using Jandirus.Core.Stats;
using Jandirus.Core.Torneio;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// (2026-12-24, o pedido 484) A BANCADA ESPIA: `--nomevistoteste`. Tres jogadores entram pela porta; o primeiro fica num corpo que nao mostra o nome dele
/// (corpo tomado, hospedeiro permanente, fusao, disfarce) e usa TODO verbo e TODA tecnica do jogo em cima do terceiro, e o terceiro nele. O cliente do
/// terceiro guarda cada pacote que o servidor lhe manda, e o nome de verdade do primeiro nao pode estar em nenhum. A lista de verbos sai do proprio codigo:
/// verbo novo entra sozinho. O controle e o mesmo passeio no proprio corpo, em que o nome aparece as dezenas.
/// </summary>
public sealed partial class GameServer
{
	private const string DeVerdade484 = "Verdadeirocp", DoCorpo484 = "Corpocp", Espiao484 = "Espiaocp", Copiado484 = "Copiadocp",
		Mascara484 = "Mascaradocp", Plateia484 = "Plateiacp";
	private static readonly string[] Contas484 = ["bancada_nv_a", "bancada_nv_b", "bancada_nv_c", "bancada_nv_d"];
	private int _ok484, _falhas484;

	private void Afirmar484(string nome, bool cond, string detalhe = "")
	{
		if (cond) _ok484++; else _falhas484++;
		GD.Print($"[nomevisto]   {(cond ? "OK   " : "FALHA")} {nome}{(detalhe.Length > 0 ? "   [" + detalhe + "]" : "")}");
	}

	private void ApagarContas484()
	{
		if (_store == null) return;
		foreach (string conta in Contas484)
			System.IO.File.Delete(System.IO.Path.Combine(_store.Pasta, AccountStore.NomeDeArquivo(conta) + ".json"));
	}

	/// <summary>Os verbos e as tecnicas que o servidor conhece, lidos do codigo dele (`cmd == "x"` e `case "x":`) e do registro das tecnicas vivas.</summary>
	private List<string> VerbosDoCodigo484()
	{
		var nomes = new SortedSet<string>(StringComparer.Ordinal);
		foreach (string f in System.IO.Directory.GetFiles(ProjectSettings.GlobalizePath("res://Server"), "GameServer*.cs"))
		{
			string n = System.IO.Path.GetFileName(f);
			if (n.Contains("Teste") || n.Contains("Palco") || n.Contains("Foto") || n.Contains("Trailer") || n.Contains("Admin")) continue;
			foreach (Match m in Regex.Matches(System.IO.File.ReadAllText(f), "(?:cmd == |case )\"([A-Za-z_0-9]{3,40})\"")) nomes.Add(m.Groups[1].Value);
		}
		return [.. nomes];
	}

	/// <summary>
	/// AS FRASES QUE CONTINUAM COM O NOME DE VERDADE, por arquivo: quantas o pedido 484 deixou, lidas uma por uma. Ou o nome e sempre de NPC, ou quem
	/// le e so a propria pessoa, ou e o vinculo que fica gravado no personagem (o amigo, o mestre, o dono do cargo), ou e do admin. Frase nova com o nome de
	/// alguem usa `NomeVisto`; se for mesmo um destes casos, a conta do arquivo sobe aqui.
	/// </summary>
	private static readonly Dictionary<string, int> Ficam484 = new()
	{
		["Admin"] = 40, ["AdminFerramentas"] = 23, ["Alertas412"] = 1, ["Alunos"] = 1, ["Amizade"] = 18, ["Animais"] = 1, ["AprendizDeKaioshin"] = 7,
		["Batismo"] = 1, ["BercoProva"] = 14, ["BillsTreino"] = 4, ["Blocos"] = 2, ["BpInicial"] = 2, ["Cadaver"] = 1, ["CampeaoDoWipe"] = 6,
		["CargoDaPatrulha"] = 2, ["CargoDuelo"] = 1, ["CargoPortas"] = 1, ["Cidade412"] = 1, ["Clima"] = 7, ["Combat"] = 1, ["Companheiros"] = 3,
		["Conquista"] = 1, ["Convivio"] = 1, ["CustosDoAlem"] = 2, ["Desejos"] = 2, ["Destruicao"] = 29, ["DestruicaoProva"] = 3, ["Dojo412"] = 2,
		["EmbateDeKi"] = 3, ["EmbateDeKiVarredura"] = 1, ["Esferas"] = 5, ["Espaco"] = 1, ["Fusao"] = 2, ["GanhoDaSaga"] = 1, ["GodKi"] = 2,
		["GravacaoPeriodica"] = 1, ["Liga412"] = 1, ["Linguas"] = 1, ["Mente"] = 3, ["MenteLista"] = 1, ["ModoDeRacas"] = 2, ["Namekuseijin"] = 1,
		["NaveGrande"] = 1, ["NaveObservar"] = 1, ["PasseEReencarnacao"] = 2, ["Patriarca"] = 5, ["PatrulhaGalactica"] = 1, ["Povoamento"] = 2,
		["RefugioProva"] = 49, ["Replay417"] = 1, ["RitualDoKaioshin"] = 1, ["Rival"] = 8, ["SagaAdmin"] = 2, ["Sagas"] = 16, ["Selo"] = 1, ["Skills"] = 1,
		["SubZonas"] = 1, ["SuperComputador"] = 2, ["Tech"] = 1, ["Tecnicas.G11"] = 1, ["Tecnicas.G12"] = 1, ["Tecnicas.G3"] = 1, ["Tecnicas.G8"] = 1,
		["TempoParado"] = 1, ["Terminal"] = 4, ["Torneio"] = 2, ["TropaDaSaga"] = 2, ["Validacoes"] = 1, ["Viagem417"] = 1, ["Viloes"] = 2,
		["ViloesDoInferno"] = 1, ["ViloesInvasores"] = 2, ["ViloesSoltos"] = 4, ["Yardrat"] = 3,
	};
	/// <summary>
	/// OS NOMES DE VERDADE QUE O CODIGO GUARDA OU PASSA ADIANTE (`DeNome = pl.Name`, `Texto(pl.Name)`), por arquivo, lidos um por um: sao de NPC, do
	/// registro que reconhece a pessoa, do admin, ou a chave de uma busca. Nome guardado pra uma frase de depois sai do `NomeVisto`.
	/// </summary>
	private static readonly Dictionary<string, int> Guardam484 = new()
	{
		["Admin"] = 5, ["AdminFerramentas"] = 1, ["Alertas412"] = 1, ["Aliados"] = 2, ["Alunos"] = 3, ["Amizade"] = 8, ["AprendizDeKaioshin"] = 2,
		["Batismo"] = 1, ["BercoProva"] = 2, ["BillsTreino"] = 2, ["Blocos"] = 1, ["Cadaver"] = 5, ["CampeaoDoWipe"] = 1, ["Campo417"] = 1,
		["Capital417"] = 1, ["CargoDaPatrulha"] = 1, ["Chat"] = 1, ["ChefeDeSaga"] = 2, ["Cidade412"] = 3, ["Companheiros"] = 1, ["Comunicacoes"] = 1,
		["Conquista"] = 2, ["Convivio"] = 1, ["CorpoLargado"] = 1, ["CriacaoRecusada"] = 1, [""] = 4, ["Desejos"] = 1, ["DestruicaoProva"] = 1,
		["DoacaoDeSupers"] = 1, ["Dojo412"] = 2, ["Eco412"] = 1, ["Ensino"] = 1, ["Esferas"] = 1, ["Expedicao412"] = 1, ["Filhos"] = 5, ["Frente412"] = 4,
		["Fusao"] = 1, ["Guilda412"] = 1, ["Incursao412"] = 1, ["Liga412"] = 2, ["Linguas"] = 5, ["MaquinasGrandes"] = 1, ["MenteLista"] = 1,
		["MenuDoDragao"] = 2, ["Municipios412"] = 1, ["Namekuseijin"] = 2, ["Nave"] = 1, ["NeoTuffle"] = 1, ["Npc"] = 1, ["PassagemDoMorto"] = 1,
		["PasseEReencarnacao"] = 2, ["Patriarca"] = 1, ["PatrulhaGalactica"] = 5, ["Projeteis"] = 1, ["RaivaDoCorpo"] = 1, ["Ranks"] = 2,
		["RefugioProva"] = 3, ["Rival"] = 2, ["Rival417"] = 1, ["Sagas"] = 3, ["SalaDoTempo"] = 1, ["Sentidos"] = 2, ["SuperEsferas"] = 1,
		["SuperShenron"] = 4, ["Tech"] = 6, ["Tecnicas.G11"] = 1, ["Tecnicas.G4"] = 1, ["TempoParado"] = 1, ["Terminal"] = 1, ["Torneio"] = 1,
		["TorneioDoCell"] = 15, ["Trailer"] = 2, ["Transmissao"] = 3, ["VagaReciclada"] = 1, ["Viagem417"] = 2, ["VidaLigada"] = 1, ["Viloes"] = 1,
		["ViloesDoInferno"] = 2, ["ViloesInvasores"] = 2, ["ViloesSoltos"] = 1, ["Yardrat"] = 1,
	};

	private static readonly string[] SoDeTeste484 = ["Palco", "Foto", "Robo"];   // montam cena pra foto; ninguem joga com eles

	/// <summary>Os `{x.Name}` de dentro das frases de um fonte: sem os comentarios e sem o que so vai pro registro (`GD.Print` e irmaos).</summary>
	private static string SemRegistro484(string fonte) => Regex.Replace(Regex.Replace(fonte, "(?m)^[ \\t]*//.*$", ""),
		"GD\\.P\\w+\\([\\s\\S]*?\\);[ \\t]*(?:\\r?\\n|$)", "\n");

	/// <summary>`x = pl.Name`, `F(pl.Name)` e `o => o.Name` -- fora os nomes de lugar.</summary>
	private static List<string> NomesGuardados484(string fonte) =>
		[.. from Match m in Regex.Matches(SemRegistro484(fonte), "(?:\\w = |[(,] ?|=> )(?:\\w+[!?]?\\.)*(\\w+)[!?]?\\.Name(?![\\w(])")
			where !LugaresNaoGente484.IsMatch(m.Groups[1].Value)
			select m.Value];

	private static readonly Regex LugaresNaoGente484 = new("(?i)^(zone|zona\\w*|z|casa|destino|volta|planeta|aqui|la|onde\\w*|saida|chave|def|d|s|terra\\w*|nova|chao)$");

	private static List<string> FrasesComONome484(string fonte)
	{
		fonte = SemRegistro484(fonte);
		return [.. from linha in fonte.Split('\n')
				   where linha.Contains('"')
				   from Match m in Regex.Matches(linha, "\\{[^{}]*\\.Name\\b[^{}]*\\}|\\w+[?!]?\\.Name \\+ \\$?\"|\" \\+ \\w+[?!]?\\.Name\\b")
				   select m.Value];
	}

	/// <summary>Quais arquivos fogem da tabela, e com que frases.</summary>
	private static List<string> ForaDaTabela484(IEnumerable<(string Nome, string[] Linhas)> fontes) =>
		[.. from f in fontes
			where f.Nome.StartsWith("GameServer", StringComparison.Ordinal) && !SoDeTeste484.Any(f.Nome.Contains)
			let fonte = string.Join('\n', f.Linhas)
			let qual = f.Nome.Length > 13 ? f.Nome[11..^3] : ""
			from regua in new[] { (Achei: FrasesComONome484(fonte), Teto: Ficam484.GetValueOrDefault(qual)),
				(Achei: NomesGuardados484(fonte), Teto: Guardam484.GetValueOrDefault(qual)) }
			where regua.Achei.Count != regua.Teto
			select $"{f.Nome} ({regua.Achei.Count}, a tabela diz {regua.Teto}): {string.Join(' ', regua.Achei.Take(12))}"];

	private void RegraDasFrases484()
	{
		GD.Print("[nomevisto] -- (E) as frases do codigo --");
		List<(string Nome, string[] Linhas)> fontes = FontesDoServidor();
		List<string> fora = ForaDaTabela484(fontes);
		foreach (string x in fora.Take(20)) GD.Print($"[nomevisto]      {x}");
		Afirmar484("(E1) nenhuma frase fora da tabela diz `{x.Name}`", fontes.Count > 300 && fora.Count == 0, $"{fontes.Count} fontes; {fora.Count} fora");
		// os contra-exemplos: a frase esquecida acusa, e o registro e o comentario nao
		(string, string[]) Fonte(string linha) => ("GameServer.Inventado.cs", ["class X", "{", linha, "}"]);
		Afirmar484("(E2) uma frase esquecida acusa", ForaDaTabela484([Fonte("\t\tAvisar(o, $\"{pl.Name} passa uma rasteira em {alvo!.Name}.\");")]).Count == 1);
		Afirmar484("(E3) ...o registro, o comentario e o nome visto nao", ForaDaTabela484([Fonte("\t\tGD.Print($\"[server] {pl.Name} caiu\");"),
			Fonte("\t\t// Avisar(o, $\"{pl.Name} caiu\");"), Fonte("\t\tAvisar(o, $\"{pl.NomeVisto} caiu.\");")]).Count == 0);
		Afirmar484("(E4) o nome guardado ou passado adiante acusa, e o de um lugar nao", ForaDaTabela484([Fonte("\t\toferta.DeNome = pl.Name;")]).Count == 1
			&& ForaDaTabela484([Fonte("\t\tAnunciarNoMundo(Frase(alvo!.Name));")]).Count == 1 && ForaDaTabela484([Fonte("\t\tstring onde = pl.Zone.Name;")]).Count == 0);
		var resposta = new System.Text.RegularExpressions.Regex(@"\{\w+!?\.NomeVisto\} (recusou|prefere esperar|não quis|aceitou)");
		(string Nome, string[] Linhas)[] doJogo = [.. fontes.Where(f => !f.Nome.Contains("Teste"))];
		List<string> aoVivo = [.. doJogo.SelectMany(f => f.Linhas.Where(l => resposta.IsMatch(l)).Select(l => f.Nome + ": " + l.Trim()))];
		Afirmar484("(E5) a resposta a um convite diz o nome da oferta, e nao o da hora", aoVivo.Count == 0 && resposta.IsMatch("{pl!.NomeVisto} recusou."),
			string.Join(" / ", aoVivo.Take(4)));
		int Conta(string arquivo, string palavra) => fontes.Where(f => f.Nome == arquivo).Sum(f => f.Linhas.Count(l => l.Contains(palavra)));
		string[] ondeSeDefine = ["GameServer.Tecnicas.G4.cs", "GameServer.Pedidos.cs", "GameServer.Desejos.cs"];   // a funcao, os cartoes e o preco do dragao
		string[] semOferta = [.. doJogo.Select(f => f.Nome).Distinct().Where(f => !ondeSeDefine.Contains(f)
			&& Conta(f, "NomeNoConvite(") > 0 != Conta(f, "AnotarOsNomes(") > 0)];
		Afirmar484("(E6) ...e quem le o nome da oferta o anotou", semOferta.Length == 0 && Conta("GameServer.Mestre.cs", "AnotarOsNomes(") == 2
			&& Conta("GameServer.SuperShenron.cs", "AnotarOsNomes(") == 2, string.Join(", ", semOferta));
	}

	/// <summary>
	/// O QUE RECONHECE A PESSOA, E NAO O CORPO: a aba People, o Sense e a lista do teleporte (as tres pela assinatura do ki) e o dono gravado na obra, que e
	/// a palavra inteira do campo -- a lapide que o ESCREVE numa frase continua sendo vazamento.
	/// </summary>
	private static bool EhRegistro484(Protocol.S2C tipo, ReadOnlySpan<byte> p, int k, int tamanho) => tipo switch
	{
		Protocol.S2C.Conhecidos or Protocol.S2C.Sentidos => true,
		Protocol.S2C.Construcoes => p[k - 2] + (p[k - 1] << 8) == tamanho + 1,
		Protocol.S2C.Chat or Protocol.S2C.EscolhaDaTecnica => p[k..].IndexOf("o seu poder"u8) is >= 0 and < 60,
		_ => false,
	};

	private void RodarBancadaDoNomeVisto(int porta)
	{
		_ok484 = _falhas484 = 0;
		GD.Print($"[nomevisto] ================ O NOME QUE OS OUTROS LEEM (o pedido 484, porta {porta}) ================");
		RegraDasFrases484();
		ApagarContas484();
		ClienteCruDeTeste[] c = [new(), new(), new(), new()];
		long relogio = AdiantoDoRelogioDeTeste;
		var mesa = new MesaDeClientesCrus(this, porta, c);
		var corpos = new List<ServerPlayer>();
		ServerPlayer? Nasce(int i, string nome, string raca)
		{
			if (!mesa.Entra(c[i]) || !mesa.Loga(c[i], Contas484[i])) return null;
			c[i].CriarPersonagem(0, new CharacterDraft
			{
				Name = nome, Race = raca, Planet = SorteioDeRaca.PlanetaDaRaca(raca), Gender = "Male", Age = 30, Porte = "Medium",
				ChosenClass = CharacterDraft.EscolhasDeClasse(raca).FirstOrDefault() ?? "", Backstory = "Personagem da bancada do nome visto, de um cliente cru.",
			});
			return mesa.Bombeia(() => c[i].NoMundo || c[i].Recusa != null, 8000) && c[i].NoMundo ? mesa.CorpoDe(Contas484[i]) : null;
		}
		try
		{
			ServerPlayer? eu = Nasce(0, DeVerdade484, "Saiyan"), outro = Nasce(1, DoCorpo484, "Namekian"), visita = Nasce(2, Espiao484, "Human");
			ServerPlayer? plateia = Nasce(3, Plateia484, "Human");
			Afirmar484("(0) PRECONDICAO: os quatro jogadores entraram pela porta", eu != null && outro != null && visita != null && plateia != null,
				string.Join(' ', c.Select(x => x.Recusa)));
			if (eu == null || outro == null || visita == null || plateia == null) return;
			ServerPlayer copiado = ForjarDonoIc(Copiado484, "Human", 30, morto: false);
			corpos.Add(copiado);
			eu.Ficha.NeoTuffle = true;
			foreach (ServerPlayer p in new[] { eu, outro, visita, plateia, copiado })
			{
				p.Ficha.BP = 1000;
				if (p.Livro != null && _skills != null) foreach (var s in _skills.Todas) p.Livro.Dar(s.Path);   // todas as portas das tecnicas abertas
			}
			Passear484(mesa, c, eu, outro, visita, plateia, copiado);
		}
		catch (Exception e) { Afirmar484("(0) a bancada foi ate o fim", false, e.ToString()); }
		finally
		{
			foreach (ServerPlayer p in corpos) try { TirarCorpoIc(p); } catch (Exception e) { GD.PrintErr($"[nomevisto] a limpeza de {p.Name}: {e.Message}"); }
			for (int i = 0; i < c.Length; i++) mesa.SaiDoJogo(c[i], Contas484[i]);
			mesa.Fecha();
			ApagarContas484();
			AdiantoDoRelogioDeTeste = relogio;
			GD.Print($"[nomevisto] ================ {_ok484} OK, {_falhas484} FALHA(S) ================");
		}
	}

	private void Passear484(MesaDeClientesCrus mesa, ClienteCruDeTeste[] c, ServerPlayer eu, ServerPlayer outro, ServerPlayer visita, ServerPlayer plateia,
		ServerPlayer copiado)
	{
		List<string> verbos = VerbosDoCodigo484();
		List<string> tecnicas = [.. _tecnicas.Keys];
		byte[] deVerdade = Encoding.UTF8.GetBytes(DeVerdade484), gritado = Encoding.UTF8.GetBytes(DeVerdade484.ToUpperInvariant());
		Fighter propria = eu.Ficha;
		(ZoneKey casa, Vec2 chao) = (eu.Zone, eu.Pos);
		string agora = "", primeiroErro = "";
		// NOMEVISTO_SO_REGRAS=1: so a fala, o nascimento da fusao e as regras (20 s em vez de 3 min) -- pra quem esta mexendo numa delas. O veredito e o inteiro.
		bool soRegras = System.Environment.GetEnvironmentVariable("NOMEVISTO_SO_REGRAS") == "1";
		if (soRegras) GD.Print("[nomevisto] SO AS REGRAS: o passeio por todas as tecnicas e verbos (C, Z, V) foi PULADO");
		bool surdo = true;   // enquanto o palco se arma ninguem conta: a frase de NASCER a fusao diz os dois nomes, de proposito
		var ouvidos = new Dictionary<string, string>();   // o que os outros receberam com o nome de verdade -> o que se fazia na hora
		var depois = new Dictionary<string, string>();    // ...e o que chegou ja com ele de volta ao proprio corpo, a vista de todos: so pra ler
		var registro = new Dictionary<Protocol.S2C, int>();   // ...e as listas que reconhecem a PESSOA, pela assinatura dela
		Func<bool> noCorpo = () => false;
		var frases = new HashSet<string>();
		static string Texto(ReadOnlySpan<byte> p) => Regex.Replace(Encoding.UTF8.GetString(p), "[^\\p{L}\\p{N}\\p{P}\\p{Zs}]+", " ").Trim();
		static string SemNumero(string x) => Regex.Replace(x, "[0-9]+([.,][0-9]+)*", "N");
		void Espiar(byte[] dado, int ini, int tam)
		{
			if (surdo || tam < 2) return;
			ReadOnlySpan<byte> p = dado.AsSpan(ini, tam);
			if (p[0] == (byte)Protocol.S2C.Chat) frases.Add(SemNumero(Texto(p[2..])));
			var tipo = (Protocol.S2C)p[0];
			foreach (byte[] nome in new[] { deVerdade, gritado })
				for (int k = p.IndexOf(nome); k >= 0;)
				{
					if (EhRegistro484(tipo, p, k, nome.Length)) registro[tipo] = registro.GetValueOrDefault(tipo) + 1;
					else (noCorpo() ? ouvidos : depois).TryAdd($"{tipo}: {SemNumero(Texto(p[Math.Max(1, k - 70)..Math.Min(tam, k + 100)]))}", agora);
					int mais = p[(k + nome.Length)..].IndexOf(nome);
					k = mais < 0 ? -1 : k + nome.Length + mais;
				}
		}
		(c[2].Espia, c[3].Espia) = (Espiar, Espiar);

		ServerPlayer NoPalco() => FusaoDe(eu.Id)?.Dono ?? eu;   // o corpo que se ve: o de quem dirige a fusao, quando ele so vai de carona
		void Curar(ServerPlayer p)
		{
			p.Combate.Corpo.Restaurar();
			(p.Combate.NocauteRestante, p.Combate.Stun) = (0, 0);
			(p.Ficha.KO, p.Ficha.dead, p.Ficha.med, p.Ficha.train, p.Ficha.fusion_cooldown_until, p.Ficha.mergulho_bloqueado_ate) = (false, false, false, false, 0, 0);
			p.Combate.SincronizarVida();
			p.Ficha.Ki = p.Ficha.MaxKi;
			p.Ficha.stamina = p.Ficha.maxstamina;
			(p.FuriaExtremaAte, p.RaivaComumAte, p.IrritadoAte) = (0, 0, 0);   // cair tantas vezes da raiva, e raiva da poder: o convite da fusao mede os dois
			RepercutirPoder(p);
		}
		void Juntos()   // os tres lado a lado no chao de sempre, inteiros
		{
			ServerPlayer[] trio = [NoPalco(), visita, plateia];
			for (int i = 0; i < trio.Length; i++)
			{
				ServerPlayer p = trio[i];
				if (p.BonecoLargado != null) VoltarDeOndeEstiver(p, "");
				p.Selo.Preso = false;
				Curar(p);
				Vec2 lugar = chao + new Vec2(i * ZoneCollision.TileSize, i == 2 ? ZoneCollision.TileSize : 0);
				if (!p.Zone.Equals(casa)) MoveToZone(p.Id, casa, lugar); else CravarPosicao(p, lugar);
			}
			(eu.AlvoId, trio[0].AlvoId, visita.AlvoId) = (visita.Id, visita.Id, trio[0].Id);
			CravarOlhar(trio[0], Facing.East);
			CravarOlhar(visita, Facing.West);
		}
		void Sozinho()
		{
			if (FusaoDe(eu.Id) is { } f) Separar(f, "bancada");
			if (eu.Ficha != propria) SairDoCorpo(eu);
			eu.Disfarce = null;
			Curar(outro);
			(copiado.Ficha.dead, copiado.Ficha.KO) = (false, false);
		}
		void Andar(int tiques) { for (int i = 0; i < tiques; i++) { AdiantoDoRelogioDeTeste += 50; Tick(); } }
		void Perto(ServerPlayer p) { if (!p.Zone.Equals(eu.Zone)) MoveToZone(p.Id, eu.Zone, eu.Pos); else CravarPosicao(p, eu.Pos); }

		(string Onde, Action Entrar, Func<bool> Vale, string Visto)[] corpos =
		[
			("NO PROPRIO CORPO", () => { }, () => eu.Ficha == propria && eu.CorpoDaPosse == null, DeVerdade484),
			("NUM CORPO TOMADO", () => { Curar(outro); outro.Combate.Nocautear(600); Perto(outro); Possuir(eu); }, () => eu.CorpoDaPosse != null, DoCorpo484),
			("NO HOSPEDEIRO PERMANENTE", () => HospedarDeVez(eu, copiado), () => eu.CorpoDaPosse != null, Copiado484),
			("NUMA FUSAO", () => { Perto(outro); Fundir(eu, outro, TipoDeFusao.Danca, estragada: false); }, () => FusaoDe(eu.Id) != null, ""),
			("DISFARCADO", () => eu.Disfarce = new DisfarceG12 { Nome = Mascara484, Raca = outro.Race, Genero = outro.Genero, Visual = outro.Visual },
				() => eu.Disfarce?.Nome == Mascara484, Mascara484),
			("DE CARONA NUMA FUSAO", () => { Perto(outro); Fundir(outro, eu, TipoDeFusao.Danca, estragada: false); }, () => FusaoDe(eu.Id)?.Passageiro == eu, ""),
		];
		string soEste = System.Environment.GetEnvironmentVariable("NOMEVISTO_SO") ?? "";   // um corpo so no passeio, pra medir depressa
		if (soEste.Length > 0) GD.Print($"[nomevisto] SO UM CORPO: o passeio dos que nao dizem '{soEste}' foi PULADO");
		foreach ((string onde, Action entrar, Func<bool> vale, string visto) in corpos.Where(x => x.Onde.Contains(soEste, StringComparison.OrdinalIgnoreCase)))
		{
			int voltas = 0, erros = 0, feitos = 0;
			noCorpo = vale;
			string chamado = visto;   // o nome que o mundo ve (o da fusao so se sabe depois de nascer)
			var relogio = System.Diagnostics.Stopwatch.StartNew();
			void Ouvir484(int ms) => mesa.Bombeia(() => false, ms);
			void Pronto()
			{
				if (!vale())
				{
					Ouvir484(6);   // o que ja saiu chega antes de o palco se rearmar
					surdo = true;
					Sozinho();
					Juntos();
					entrar();
					voltas++;
					Juntos();
					Ouvir484(16);
					surdo = false;
				}
				else Juntos();
				if (visto.Length == 0) chamado = NoPalco().NomeDeFusao;
			}
			surdo = true;
			Sozinho();
			Juntos();
			Pronto();
			Afirmar484($"(P) PRECONDICAO: {onde} o palco esta de pe", vale());
			Ouvir484(120);
			surdo = false;
			// A FALA: quem le o chat ve a boca que falou, e o nome em cima dela. So o OOC e do jogador, e fala com o nome dele.
			Protocol.Fala[] canais = [Protocol.Fala.Diz, Protocol.Fala.Sussurro, Protocol.Fala.Pensa, Protocol.Fala.Emote, Protocol.Fala.Looc, Protocol.Fala.Ooc];
			foreach (Protocol.Fala canal in canais)
			{
				Pronto();
				frases.Clear();
				AdiantoDoRelogioDeTeste += 10_000;
				Falar(eu, canal, "frase da bancada", digitada: true);
				Ouvir484(40);
				string li = frases.FirstOrDefault(x => x.Contains("frase da bancada")) ?? "";
				string autor = canal == Protocol.Fala.Ooc ? DeVerdade484 : chamado;
				if (NoPalco() != eu && canal != Protocol.Fala.Ooc)   // quem vai de carona fala no bolso da fusao: ninguem ouve
				{
					Afirmar484($"(F) {onde}: a fala ({canal}) nao chega a ninguem", li.Length == 0, li);
					continue;
				}
				Afirmar484($"(F) {onde}: a fala ({canal}) sai em nome de {autor}",
					li.Contains(autor) && (autor == DeVerdade484 || !li.Contains(DeVerdade484)), li);
			}
			if (soRegras) continue;
			ouvidos.Clear();
			depois.Clear();
			registro.Clear();
			frases.Clear();
			void Faz(ServerPlayer quem, string nome, Action agir, int tiques, int adianto, bool caido = false)
			{
				Pronto();
				AdiantoDoRelogioDeTeste += adianto;
				if (FusaoDe(eu.Id) is { } f) (f.UltimoDreno, f.Energia) = (NowMs(), f.EnergiaMax);
				if (caido) (quem == eu ? visita : NoPalco()).Combate.Nocautear(30);
				agora = $"{(quem == eu ? "ele" : "o espiao")}: {nome}{(caido ? " no caido" : "")}";
				try { agir(); Andar(tiques); }
				catch (Exception e) { if (erros++ == 0) primeiroErro = $"{agora}: {e.GetType().Name} {e.Message} {e.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}"; }
				if (++feitos % 6 == 0) Ouvir484(4);
			}
			(ServerPlayer Quem, ServerPlayer Alvo)[] lados = [(eu, visita), (visita, eu)];
			foreach (bool caido in new[] { false, true })
				foreach ((ServerPlayer quem, ServerPlayer alvo) in lados)
				{
					foreach (string t in tecnicas) Faz(quem, t, () => UsarTecnica(quem, t), tiques: caido ? 1 : 4, adianto: 20_000, caido);
					string comoSeChama = alvo == eu ? chamado : alvo.Name;
					foreach (string t in tecnicas) Faz(quem, $"{t}:{comoSeChama}", () => UsarTecnica(quem, $"{t}:{comoSeChama}"), tiques: 1, adianto: 20_000, caido);
					foreach (string v in caido ? [] : verbos)
					{
						if (v is "sair" or "apagar_personagem" or "trocar_personagem" or "reencarnar") continue;
						foreach (string arg in new[] { "", alvo.Id.ToString(), comoSeChama })
							Faz(quem, $"{v} {arg}", () => Verbo(quem, v, arg), tiques: feitos % 5 == 0 ? 1 : 0, adianto: 1000, caido);
					}
				}
			// A LUTA: a surra que derruba, a que mata, e a que vem de quem esta no corpo do outro
			foreach ((ServerPlayer quem, ServerPlayer alvo) in lados)
				foreach (bool letal in new[] { false, true })
					for (int volta = 0; volta < 3; volta++)
						Faz(quem, letal ? "surra letal" : "surra", () =>
						{
							(ServerPlayer bate, ServerPlayer apanha) = (quem == eu ? NoPalco() : quem, alvo == eu ? NoPalco() : alvo);
							bate.Combate.Letal = apanha.Combate.Letal = letal;
							foreach (BodyPart m in apanha.Combate.Corpo.Partes) m.Vida = Math.Min(m.Vida, m.VidaMax * 0.03);
							apanha.Combate.SincronizarVida();
							for (int i = 0; i < 25 && vale(); i++) { Atacar(bate, i % 2 == 0 ? Protocol.Golpe.Leve : Protocol.Golpe.Pesado); Andar(8); }
						}, tiques: 40, adianto: 60_000);
			Ouvir484(300);
			int comOVisto = chamado.Length == 0 ? 0 : frases.Count(x => x.Contains(chamado));
			GD.Print($"[nomevisto] -- {onde}: {feitos} acoes em {relogio.ElapsedMilliseconds} ms, {voltas} voltas ao palco, {erros} erros; "
				+ $"os outros leram {frases.Count} frases, {comOVisto} com o nome visto ({chamado}), {ouvidos.Count} com o de verdade; "
				+ $"{depois.Count} depois de sair do corpo; listas por assinatura: {string.Join(' ', registro.Select(x => $"{x.Key} {x.Value}"))}"
				+ (primeiroErro.Length > 0 ? "; o 1o erro: " + primeiroErro : ""));
			primeiroErro = "";
			if (onde == "NO PROPRIO CORPO")
				Afirmar484("(C) CONTROLE: no proprio corpo os outros leem o nome de verdade as dezenas", ouvidos.Count >= 50, $"{ouvidos.Count}");
			else
			{
				foreach ((string x, string quando) in ouvidos.Take(600)) GD.Print($"[nomevisto]      VAZOU ({onde}, {quando}) {x}");
				foreach ((string x, string quando) in depois.Take(60)) GD.Print($"[nomevisto]      depois ({onde}, {quando}) {x}");
				Afirmar484($"(Z) {onde}: nada do que os outros recebem diz o nome de verdade", ouvidos.Count == 0, $"{ouvidos.Count} vazamentos");
				// quem vai de carona nao age no mundo: as frases com o nome do corpo sao so as do que os outros fazem NELE
				int piso = onde.StartsWith("DE CARONA", StringComparison.Ordinal) ? 20 : 40;
				Afirmar484($"(V) ...e as frases seguem saindo, com o nome do corpo ({onde})", comOVisto >= piso, $"{comOVisto}");
			}
		}
		// A FUSAO QUE NASCE num corpo que nao e o dele: o nome dela e a frase saem dos nomes que o mundo via
		GD.Print("[nomevisto] -- (N) a fusao que nasce num corpo tomado ou disfarcado --");
		foreach ((string onde, Action entrar, _, string visto) in corpos)
		{
			if (visto.Length == 0 || visto == DoCorpo484) continue;   // o hospede do corpo tomado e quem se funde com ele aqui
			Sozinho();
			Juntos();
			entrar();
			Perto(outro);
			mesa.Bombeia(() => false, 40);
			(surdo, noCorpo) = (false, () => true);
			frases.Clear();
			ouvidos.Clear();
			List<string> todos = Ouvir(() => Fundir(eu, outro, TipoDeFusao.Danca, estragada: false));
			mesa.Bombeia(() => false, 60);
			surdo = true;
			string nome = Fusao.NomeDaFusao(TipoDeFusao.Danca, visto, DoCorpo484), nasceu = $"{visto} e {DoCorpo484} se fundem em {nome}";
			Afirmar484($"(N1) {onde}: o nome da fusao sai do nome que o mundo via", eu.NomeDeFusao == nome, $"{eu.NomeDeFusao} / {nome}");
			Afirmar484($"(N2) {onde}: a frase do nascimento tambem", frases.Any(x => x.Contains(nasceu)), nasceu);
			Afirmar484($"(N3) {onde}: ...e o passageiro le quem dirige", todos.Any(x => x.Contains($"Quem dirige e {visto};")), todos.LastOrDefault() ?? "");
			if (visto != DeVerdade484)
				Afirmar484($"(N4) {onde}: ninguem le o nome de verdade", ouvidos.Count == 0 && !todos.Any(x => x.Contains(DeVerdade484)),
					string.Join(" / ", ouvidos.Keys.Take(3)));
		}

		// OS CONSERTOS FEITOS A MAO, um por um: o passeio de cima diz que o nome nao vaza; aqui, que cada regra diz o nome CERTO.
		GD.Print("[nomevisto] -- (M) regra por regra --");
		const int Tomado = 1, Permanente = 2, Fundido = 3, Disfarcado = 4;
		void Regra(string nome, bool cond, string detalhe = "") => Afirmar484("(M) " + nome, cond, detalhe);
		void Vestir(int qual) { surdo = true; Sozinho(); Juntos(); Tick(); corpos[qual].Entrar(); Juntos(); }   // o tique apaga o nome de quem caiu na cena de antes
		List<string> Leem(Action gesto)   // o que a visita e a plateia leem no chat enquanto isto acontece
		{
			mesa.Bombeia(() => false, 120);   // a troca de corpo manda muita coisa, e a fala espera a vez dela na fila da rede
			frases.Clear();
			_ultimaFala.Clear();                 // o intervalo entre duas falas da mesma boca (`MsEntreFalas`) calaria o segundo emote
			(surdo, noCorpo) = (false, () => false);
			gesto();
			mesa.Bombeia(() => false, 250);
			surdo = true;
			return [.. frases];
		}
		string Cartoes(ServerPlayer p) { var l = new List<PedidoNaTela>(); PedidosDe(p, l); return string.Join(" / ", l.Select(x => x.Texto)); }
		static string Algumas(IEnumerable<string> x, string trecho) => string.Join(" / ", x.Where(y => y.Contains(trecho)).Take(3));

		// 1. quem entra num corpo, e quem se disfarca, diz isso com a propria boca -- ANTES de trocar
		Vestir(0);
		outro.Combate.Nocautear(600);
		Perto(outro);
		List<string> leram = Leem(() => Possuir(eu));
		string Tudo() => string.Join(" / ", leram.Take(8));
		Regra("a possessao: a frase sai da boca do Tuffle",
			leram.Any(x => x.Contains(DeVerdade484) && x.Contains($"entra no corpo de {DoCorpo484},")), Algumas(leram, "corpo de"));
		Vestir(0);
		leram = Leem(() => HospedarDeVez(eu, copiado));
		Regra("...a do hospedeiro permanente tambem",
			leram.Any(x => x.Contains(DeVerdade484) && x.Contains($"toma o corpo de {Copiado484},")), Algumas(leram, "corpo de"));
		Vestir(0);
		leram = Leem(() => ImitarG12(eu));
		Regra("...e a de quem se disfarca", eu.Disfarce?.Nome == Espiao484
			&& leram.Any(x => x.Contains(DeVerdade484) && x.Contains($"treme e toma a forma de {Espiao484}!")), Algumas(leram, "forma de"));

		// 2. as copias do corpo: o nome e a cara que se veem
		var comCampos = new System.Text.Json.JsonSerializerOptions { IncludeFields = true };
		string Cara(ServerPlayer p) => $"{DisfarceDe(p)?.Raca ?? p.Race}|{DisfarceDe(p)?.Genero ?? GeneroDoCorpo(p)}|"
			+ System.Text.Json.JsonSerializer.Serialize(VisualVisivel(p), comCampos);
		foreach (int qual in new[] { Tomado, Permanente, Fundido, Disfarcado })
		{
			Vestir(qual);
			var maquina = new Obra { Id = 484_004, Tipo = "Simulator", X = eu.Pos.X, Y = eu.Pos.Y };
			(string Quem, ServerPlayer Copia, string Fim)[] copias =
			[
				("a copia do Split Form", CriarSplitformG12(eu), " Copy"),
				("a simulacao", CriarSimulacao(eu, maquina, Jandirus.Core.Tech.Simulador.TetoDeFabrica), " Simulation"),
				("o reflexo da mente", CriarClone(eu, eu.Zone), " (mente)"),
			];
			foreach ((string quemE, ServerPlayer copia, string fim) in copias)
			{
				Regra($"{quemE} tem o nome e a cara que se veem ({corpos[qual].Onde})", copia.Name == eu.NomeVisto + fim && copia.NomeVisto == copia.Name
					&& Cara(copia) == Cara(eu) && Cara(eu) != Cara(visita), $"{copia.Name} / {copia.NomeVisto}; a cara {(Cara(copia) == Cara(eu) ? "igual" : "OUTRA")}");
				TirarCorpoIc(copia);
			}
		}

		// 3. o `quem`
		foreach (int qual in new[] { Tomado, Fundido, Disfarcado })
		{
			Vestir(qual);
			List<string> lista = Ouvir(() => VerboQuem(visita)), doAdmin = Ouvir(() => VerboQuem(visita, admin: true));
			int escondidos = qual == Disfarcado ? 0 : 1;   // o hospede do corpo tomado, e o passageiro da fusao
			Regra($"o `quem` diz cada corpo uma vez, com o nome que ele mostra ({corpos[qual].Onde})", lista.Count(x => x.Contains(eu.NomeVisto + " (")) == 1
				&& !lista.Any(x => x.Contains(DeVerdade484)) && lista.Count == doAdmin.Count - escondidos, $"{lista.Count} linhas: {Algumas(lista, eu.NomeVisto)}");
			Regra($"...e o do admin segue com o de verdade ({corpos[qual].Onde})",
				doAdmin.Count(x => x.Contains(DeVerdade484 + " (")) == 1, Algumas(doAdmin, DeVerdade484));
		}

		// 4. o nome digitado: o de verdade nao acha ninguem (a resposta juntaria os dois), e o visto acha
		foreach (int qual in new[] { Tomado, Fundido, Disfarcado })
			foreach (string t in new[] { "Telepathy", "Observe" })
			{
				Vestir(qual);
				string dito = t == "Telepathy" ? ":oi" : "";
				AdiantoDoRelogioDeTeste += 20_000;
				List<string> peloReal = Ouvir(() => UsarTecnica(visita, $"{t}:{DeVerdade484}{dito}"));
				string nome = eu.NomeVisto;
				AdiantoDoRelogioDeTeste += 20_000;
				List<string> peloVisto = Ouvir(() => UsarTecnica(visita, $"{t}:{nome}{dito}"));
				visita.Ficha.observingnow = 0;
				Regra($"{t}: digitar o nome de verdade nao acha ninguem, e o nome visto acha ({corpos[qual].Onde})",
					!peloReal.Any(x => x.Contains(nome)) && peloVisto.Any(x => x.Contains(nome) && !x.Contains($"'{nome}'")),
					$"{peloReal.FirstOrDefault()} / {peloVisto.FirstOrDefault()}");
			}
		Vestir(Tomado);
		Regra("a lista do dragao acha pelo nome visto, e nunca o hospede escondido", AcharNaLista([outro, eu], DoCorpo484) == eu && !AtendePor(outro, DoCorpo484));
		Regra("...e nem ela acha pelo de verdade", AcharNaLista([outro, eu], DeVerdade484) == null);

		// ...o estudo segue a pessoa: o nome que ela mostra muda no meio, e outro corpo passa a mostrar o de antes
		Vestir(Disfarcado);
		Regra("o log diz de quem e o nome que o anuncio mostra", DeQuemFala($"{Mascara484} pede RIQUEZA") == $" [{Mascara484} = {DeVerdade484}]"
			&& DeQuemFala($"{Espiao484} pede RIQUEZA").Length == 0, DeQuemFala($"{Mascara484} pede RIQUEZA"));
		string doEstudo = string.Join(" / ", Ouvir(() => EstudarOutroG13(visita, "#" + eu.Id)));
		bool estudava = visita.Ficha.studying == 1;
		(plateia.Disfarce, eu.Disfarce) = (eu.Disfarce, null);
		CravarPosicao(plateia, visita.Pos + new Vec2(0, 60 * ZoneCollision.TileSize));   // longe do alcance: quem procura o nome acha so esta
		leram = Leem(PassoDoEstudoG13);
		Regra("o estudo segue a pessoa, e nao o nome que ela mostrava", estudava && visita.Ficha.studying == 1 && !leram.Any(x => x.Contains("perde seu alvo")),
			$"estudava {estudava} ({doEstudo}); {Algumas(leram, "estud")}");
		plateia.Disfarce = null;
		if (visita.Ficha.studying == 1) Ouvir(() => EstudarOutroG13(visita, ""));

		// 5. A QUEDA: a fusao se desfaz DENTRO do golpe, e a frase dele sai depois
		void Derrubar(ServerPlayer p, ServerPlayer porQuem) { p.Combate.Nocautear(30); AoPerderALuta(p, porQuem, morreu: false); }
		// O tique virou entre a queda e a frase (a conta que diz a frase corre antes da do golpe, ou num relogio dela): a graca acabou, e so o nome guardado sabe
		void Virou() => _tickCount++;
		Vestir(Fundido);
		string fusao = eu.NomeDeFusao;
		depois.Clear();
		Leem(() => Derrubar(eu, visita));
		Regra("a fusao que cai atende pelo nome dela ate o fim do tique", FusaoDe(eu.Id) == null && eu.NomeVisto == fusao, eu.NomeVisto);
		Regra("...e o pacote da aparencia, que sai na hora e nao volta, ja leva o dele",
			eu.NomeNaTela == DeVerdade484 && depois.Keys.Any(x => x.StartsWith("PeerLook", StringComparison.Ordinal)), string.Join(" / ", depois.Keys.Take(4)));
		Tick();
		Regra("...e no tique seguinte as frases tambem", eu.NomeVisto == DeVerdade484, eu.NomeVisto);
		// ...e quem veste outro corpo no MESMO tique ja mostra o novo
		foreach ((string qual, Action entrar, string mostra) in new (string, Action, string)[]
		{
			("o do hospedeiro", () => HospedarDeVez(eu, copiado), Copiado484),
			("o corpo tomado", () => { outro.Combate.Nocautear(600); Perto(outro); Possuir(eu); }, DoCorpo484),
			("a outra fusao", () => { Perto(copiado); Fundir(eu, copiado, TipoDeFusao.Danca, estragada: false); }, ""),
		})
		{
			Vestir(Fundido);
			string antes = eu.NomeDeFusao;
			Derrubar(eu, visita);
			string caido = eu.NomeVisto;
			Curar(eu);
			entrar();
			Regra($"...e quem veste {qual} no mesmo tique ja mostra o novo", caido == antes && eu.NomeVisto != antes
				&& eu.NomeVisto == (mostra.Length > 0 ? mostra : eu.NomeDeFusao), $"{antes} -> {eu.NomeVisto}");
		}
		// ...com um soco DE VERDADE: o Spirit Fist fala depois do dano, e ai a fusao que ele derrubou ja nao existe
		Vestir(Fundido);
		fusao = eu.NomeDeFusao;
		(double Meu, double Dela) poder = (eu.Ficha.BP, visita.Ficha.BP);
		leram = [];
		int socos = 0;
		for (; socos < 60 && FusaoDe(eu.Id) != null; socos++)   // a esquiva e o acaso do golpe: um dos primeiros costuma bastar
		{
			foreach (BodyPart m in eu.Combate.Corpo.Partes) m.Vida = Math.Min(m.Vida, m.VidaMax * 0.01);
			eu.Combate.SincronizarVida();
			CravarPosicao(visita, eu.Pos + new Vec2(ZoneCollision.TileSize, 0));
			CravarOlhar(visita, Facing.West);
			(visita.Ficha.stamina, visita.Combate.Recarga) = (visita.Ficha.maxstamina, 0);
			AdiantoDoRelogioDeTeste += 20_000;
			leram = Leem(() => PunhoEspiritual(visita));
		}
		Regra("o soco que derruba a fusao ainda a chama pelo nome", FusaoDe(eu.Id) == null && leram.Any(x => x.Contains($"estoura em {fusao}"))
			&& !leram.Any(x => x.Contains(DeVerdade484)), $"{socos} soco(s); {string.Join(" / ", leram.Take(4))}");
		(eu.Ficha.BP, visita.Ficha.BP) = (poder.Meu, poder.Dela);   // bater numa fusao rende muito, e os convites la embaixo medem os dois poderes

		// ...quem vai de carona numa fusao: uma mente e uma energia so pros outros, e o outro lado dele segue falando com ele
		Vestir(5);
		string daFusao = outro.NomeDeFusao;
		List<string> Diz(ServerPlayer quem, string arg) { _prontoTelepatiaG4.Clear(); return leram = Ouvir(() => TelepatiaG4(quem, arg)); }
		bool SoAFusao() => leram.Count(x => x.Contains(daFusao)) >= 1 && !leram.Any(x => x.Contains(DeVerdade484) || x.Contains($"{daFusao}, {daFusao}"));
		Diz(visita, "");
		Regra("a lista da Telepatia tem a fusao uma vez so", leram.Count(x => x.Contains("você alcanca")) == 1 && SoAFusao(), Tudo());
		Regra("...e o botao e o nome de quem vai de carona nao o acham", Diz(visita, $"#{eu.Id}:oi").All(x => x.Contains("não acho essa mente"))
			&& Diz(visita, $"{DeVerdade484}:oi").All(x => x.Contains("não ha ninguém chamado")), Tudo());
		Diz(visita, $"{daFusao}:recado pra fusao");
		Regra("...o que se diz a fusao chega aos dois", leram.Count(x => x.Contains($"{Espiao484} diz na sua mente, 'recado pra fusao'")) == 2 && SoAFusao(), Tudo());
		Diz(eu, $"#{visita.Id}:recado de quem vai de carona");
		Regra("...e o que ele diz aos outros sai com o nome da fusao",
			leram.Any(x => x.Contains($"{daFusao} diz na sua mente, 'recado de quem vai de carona'")) && SoAFusao(), Tudo());
		Diz(outro, "");
		Regra("...mas o outro lado o acha pelo nome dele", leram.Any(x => x.Contains(DeVerdade484)), Tudo());
		Diz(outro, $"{DeVerdade484}:recado pro outro lado");
		Regra("...e fala so com ele", leram.Count(x => x.Contains($"{DoCorpo484} diz na sua mente, 'recado pro outro lado'")) == 1
			&& leram.Any(x => x.Contains($"você diz na mente de {DeVerdade484}")), Tudo());
		Diz(eu, $"#{outro.Id}:resposta");
		Regra("...e ele responde com o nome dele", leram.Count(x => x.Contains($"{DeVerdade484} diz na sua mente, 'resposta'")) == 1, Tudo());
		visita.Ficha.observingnow = 0;
		leram = Ouvir(() => ObservarG11(visita, ""));
		Regra("a lista do Observar tem a fusao uma vez so", leram.Any(x => x.Contains("consegue seguir:")) && SoAFusao(), Tudo());
		leram = Ouvir(() => { ObservarG11(visita, $"#{eu.Id}"); ObservarG11(visita, DeVerdade484); });
		Regra("...e nao acha quem vai de carona", visita.Ficha.observingnow == 0 && leram.Count == 2
			&& leram[0].Contains("nao consegue achar") && leram[1].Contains("nao ha ninguem chamado"), Tudo());
		Regra("a lista de Saiyajins do desejo nao tem quem vai de carona", !SaiyajinsDeMolde(visita).Contains(eu));
		(ZoneKey ondeEstava, eu.SalaPreso, outro.Zone) = (outro.Zone, true, ZoneKey.Premade(ZonaDaSala));
		_avisoDePrisao.Remove(outro.Id);
		leram = [PorQueNaoSaiDaqui(outro), .. Ouvir(() => APrisaoRecusaASaida(outro, new() { Zona = "Terra" }))];
		(eu.SalaPreso, outro.Zone) = (false, ondeEstava);
		Regra("a fusao que carrega um preso da Sala le quem ele e, na porta e no teleporte",
			leram.Count(x => x.Contains(DeVerdade484)) == 2 && !leram.Any(x => x.Contains(daFusao)), Tudo());
		PassarOControle(outro);
		Diz(visita, "");
		Regra("a troca de volante troca quem vai de carona", eu.NomeVisto == daFusao && outro.NomeVisto == daFusao && AtendePor(eu, daFusao)
			&& SoAFusao(), $"{eu.NomeVisto}/{outro.NomeVisto}; {Tudo()}");
		Regra("...e o nome da fusao digitado so acha quem dirige", !AtendePor(outro, daFusao));
		Sozinho();
		Regra("...e separados cada um volta ao seu nome", eu.NomeVisto == DeVerdade484 && outro.NomeVisto == DoCorpo484, $"{eu.NomeVisto}/{outro.NomeVisto}");

		// 6. O QUE COMECA COM UM NOME E SE CONTA DEPOIS diz o do comeco
		Vestir(Fundido);
		fusao = eu.NomeDeFusao;
		(eu.AgarrandoId, eu.ModoDoAgarrao) = (visita.Id, ModoDeAgarrao.Segurando);
		_cargaG3.Remove(eu.Id);
		string recusa = string.Join(" / ", Ouvir(() => AutodestruirG11(eu)));
		bool armou = _cargaG3.ContainsKey(eu.Id);
		leram = Leem(() => { Derrubar(eu, visita); Virou(); PulsoG3(); });   // o pulso das cargas e um relogio da cena, fora do `Tick`
		(eu.AgarrandoId, eu.ModoDoAgarrao) = (0, ModoDeAgarrao.Nenhum);
		Regra("a autodestruicao que se perde na queda diz o nome da fusao", armou && leram.Any(x => x.Contains($"{fusao} perde o controle da situacao")),
			$"armou {armou} ({recusa}); {Algumas(leram, "controle")}");
		Vestir(Disfarcado);
		AgendarAtrasoG10(eu, visita, NowMs(), 1, espalhado: false, letal: false, nome: "choque");
		leram = Leem(() => { eu.Disfarce = null; PulsoG10(); });
		Regra("o eco do golpe diz com que nome ele bateu", leram.Any(x => x.Contains($"o choque de {Mascara484} ainda ecoa")), Algumas(leram, "ecoa"));

		// ...a disputa de ki: dois raios de frente, e quem cai fundido a perde com o nome da fusao
		Vestir(Fundido);
		fusao = eu.NomeDeFusao;
		if (MapaDaZona(casa) is { } mapa)
		{
			const int T = ZoneCollision.TileSize;
			(int cx, int cy) = ((int)(chao.X / T), (int)(chao.Y / T));
			(int X, int Y)? faixa = null;
			for (int raio = 0; raio < 40 && faixa == null; raio++)
				for (int y = cy - raio; y <= cy + raio && faixa == null; y++)
					for (int x = cx - raio; x <= cx + raio && faixa == null; x++)
						if (y > 2 && x > 2 && Enumerable.Range(0, 12).All(d => !mapa.BlockedCell(x + d, y) && !mapa.BlockedCell(x + d, y + 1))) faixa = (x, y);
			if (faixa is { } f0)
			{
				Vec2 Tile(int x, int y) => new(x * T + 16, y * T + 16);
				CravarPosicao(eu, Tile(f0.X, f0.Y));
				CravarPosicao(visita, Tile(f0.X + 9, f0.Y));
				CravarPosicao(plateia, Tile(f0.X + 4, f0.Y + 1));
				CravarOlhar(eu, Facing.East);
				CravarOlhar(visita, Facing.West);
				(eu.Ficha.Ki, visita.Ficha.Ki) = (eu.Ficha.MaxKi, visita.Ficha.MaxKi);
				Canalizar(eu, "Ki_Wave", 1, SemDeflexao());
				Canalizar(visita, "Ki_Wave", 1, SemDeflexao());
				for (int i = 0; i < 200 && !_emEmbateDeKi.ContainsKey(eu.Id); i++) Andar(1);
			}
		}
		bool disputa = _emEmbateDeKi.ContainsKey(eu.Id) && eu.NomeDeFusao == fusao;
		leram = Leem(() => { Derrubar(eu, visita); Virou(); Andar(4); });
		Regra("a disputa de ki que a queda decide diz o nome da fusao", disputa && leram.Any(x => x.Contains($"{Espiao484} vence a disputa de ki contra {fusao}.")),
			$"disputa {disputa}; {Algumas(leram, "disputa")}");

		// ...o duelo pelo titulo: do desafio ao fim, com o nome com que ele desafiou
		void Desafia()
		{
			Vestir(Disfarcado);
			eu.Ficha.godki = new GodKiState { awakened = true, mastery = 70 };
			(_duelo.EmDuelo, _desafianteEsperando) = (false, "");
			(_duelo.TituloDesde, _duelo.UltimoDuelo) = (NowMs() - Duelo.Carencia - 1, NowMs() - Duelo.Intervalo - 1);
			recusa = string.Join(" / ", Ouvir(() => VerboDesafiar(eu)));
		}
		_tronos["godofdestruction"] = plateia.Conta;
		ReconciliarDadiva(plateia);
		Desafia();
		Regra("o cartao do desafio diz o nome visto", Cartoes(plateia).Contains($"{Mascara484} DESAFIA o seu título"), $"{Cartoes(plateia)} | {recusa}");
		DisfarceG12? mascara = eu.Disfarce;
		eu.Disfarce = null;
		Regra("...e segue com ele sem o disfarce", Cartoes(plateia).Contains($"{Mascara484} DESAFIA o seu título"), Cartoes(plateia));
		eu.Disfarce = mascara;
		leram = Leem(() => { VerboResponderDesafio(plateia, aceitou: true); eu.Disfarce = null; Derrubar(eu, plateia); PassoDoDueloEmCurso(_dueloComeca + 1); });
		Regra("...e o fim do duelo diz o do comeco dele, com ele ja sem o disfarce",
			!_duelo.EmDuelo && leram.Any(x => x.Contains(Mascara484)) && !leram.Any(x => x.Contains(DeVerdade484)), string.Join(" / ", leram.Take(6)));
		Desafia();
		eu.Disfarce = null;
		leram = Leem(() => { VerboResponderDesafio(plateia, aceitou: true); Derrubar(eu, plateia); PassoDoDueloEmCurso(_dueloComeca + 1); });
		Regra("...e quem tira o disfarce antes do aceite luta com o nome que a arena ve",
			!_duelo.EmDuelo && leram.Any(x => x.Contains(DeVerdade484)) && !leram.Any(x => x.Contains(Mascara484)), string.Join(" / ", leram.Take(4)));
		bool SoVisto(params string[] pedacos) => pedacos.All(y => leram.Any(x => x.Contains(y)))
			&& !leram.Any(x => x.Contains(DeVerdade484, StringComparison.OrdinalIgnoreCase));
		void SemTrono(string cargo) { _tronos.Remove(cargo); ReconciliarDadiva(eu); ReconciliarDadiva(plateia); }
		Desafia();
		leram = Leem(() => { VerboResponderDesafio(plateia, aceitou: true); eu.Disfarce = null; Derrubar(plateia, eu); PassoDoDueloEmCurso(_dueloComeca + 1); });
		Regra("...e a vitoria e a posse do titulo tambem", !_duelo.EmDuelo
			&& SoVisto($"{Mascara484} DERROTOU o God of Destruction", $"{Mascara484} assumiu o cargo de"), Tudo());
		var tarefaDeAntes = (_tarefaAlvo, _tarefaNomeDoAlvo, _tarefaPrazo, _tarefaProxima, _tarefaFalhas, _tarefaPlanetaChave, _tarefaPlanetaNome);
		_tronos["godofdestruction"] = plateia.Conta;
		ReconciliarDadiva(plateia);
		foreach (bool sorteada in new[] { false, true })
		{
			Vestir(Disfarcado);
			(_tarefaAlvo, _tarefaNomeDoAlvo) = ("", "");
			eu.Karma = -1_000_000;
			leram = Leem(() => { if (sorteada) SortearTarefaDoDeus(NowMs()); else DeusChamadoPelaPatrulha(eu); });
			Regra($"a tarefa do Deus {(sorteada ? "sorteada" : "que a Patrulha pede")} diz o nome visto", SoVisto($"NOVA TAREFA -- ELIMINAR {Mascara484}"), Tudo());
			leram = Leem(() => { eu.Disfarce = null; VerboStatusDoTitulo(plateia); TarefaCumprida(); });
			Regra($"...e o painel e o fim dela ({(sorteada ? "a sorteada" : "a da Patrulha")}), com ele ja sem o disfarce",
				SoVisto($"ELIMINAR a ameaca {Mascara484}", $"TAREFA CUMPRIDA ({Mascara484})",
				$"(a ameaca {Mascara484} foi eliminada)"), Tudo());
		}
		// ...e quem vai de carona numa fusao nao se sorteia: a tarefa diria o nome dela, e a morte dela e a de quem controla
		Vestir(5);
		(_tarefaAlvo, _tarefaNomeDoAlvo) = ("", "");
		string[] ameacas = [.. _players.Values.Where(p => p.Peer != null && EhAmeacaAoEquilibrio(p, ContaDoDeus)).Select(p => p.Name)];
		leram = Leem(() => SortearTarefaDoDeus(NowMs()));
		Regra("a tarefa do Deus nao sorteia quem vai de carona", ameacas is [DeVerdade484] && _tarefaAlvo.Length == 0 && !leram.Any(x => x.Contains("ELIMINAR")),
			$"ameacas: {string.Join(", ", ameacas)}; {Tudo()}");
		RankDef caca = Cargos.Todos.First(r => MissoesDeCargo.ServeDeAlvo(r.Maligno, EhVilao(eu), eu.Karma));
		bool Cacado() => Enumerable.Range(0, 60).Any(_ => SortearAlvoDeCaca(caca, plateia) == eu);
		bool deCarona = Cacado();
		Sozinho();
		Regra("...nem a caca de um cargo, que sozinho o acha", !deCarona && Cacado(), $"{caca.Nome}: de carona {deCarona}");
		eu.Karma = 0;
		(_tarefaAlvo, _tarefaNomeDoAlvo, _tarefaPrazo, _tarefaProxima, _tarefaFalhas, _tarefaPlanetaChave, _tarefaPlanetaNome) = tarefaDeAntes;
		SemTrono("godofdestruction");
		Vestir(Disfarcado);
		void Desafiar()   // a historia do Bills dorme na bancada, e o tique do `Vestir` tira o corpo dele
		{
			if (_bills.Corpo == null) NascerODivino(_bills, casa, chao + new Vec2(6 * ZoneCollision.TileSize, 0));
			ComecarODesafio(eu, _bills);
		}
		leram = Leem(Desafiar);
		Regra("o desafio ao Bills diz o nome visto", SoVisto($"Bills (Deus) VS {Mascara484} (desafiante)"), Tudo());
		leram = Leem(() =>
		{
			eu.Disfarce = null;
			if (_bills is { Corpo: { } deus, Sessao: { } sessao }) VirarNaFury(deus, sessao);
			EncerrarASessao(_bills, FimDaSessao.Intrometido);
		});
		Regra("...e a virada e o fim dele tambem", SoVisto($"no duelo pelo título contra {Mascara484}!", $"O duelo de {Mascara484} contra Bills foi ANULADO"), Tudo());
		foreach (FimDaSessao fim in new[] { FimDaSessao.ParceiroSaiu, FimDaSessao.MestreCaiu })
		{
			Vestir(Disfarcado);
			Desafiar();
			eu.Disfarce = null;
			leram = Leem(() => EncerrarASessao(_bills, fim));
			Regra(fim == FimDaSessao.MestreCaiu ? "...e a coroacao" : "...e o titulo defendido", fim == FimDaSessao.MestreCaiu
				? SoVisto($"{Mascara484} DERROTOU Bills", $"{Mascara484} assumiu o cargo de") : SoVisto($"defendeu seu título contra {Mascara484}."), Tudo());
		}
		_cenaDivina = false;
		RetirarODivino(_bills);
		SemTrono("godofdestruction");

		// ...o herdeiro do trono de Vegeta: duas frases seguidas, um nome so
		Vestir(Disfarcado);
		_tronos[Sucessao.ReiDeVegeta] = plateia.Conta;
		_herdeirosDeVegeta.Add(eu.Conta);
		leram = Leem(() => SucessaoPorMorte(plateia, visita));
		_herdeirosDeVegeta.Remove(eu.Conta);
		SemTrono(Sucessao.ReiDeVegeta);
		Regra("o herdeiro do trono de Vegeta tem um nome so", SoVisto($"{Mascara484} herda o trono", $"{Mascara484} assumiu o cargo de"), Tudo());

		// ...o ritual do Kaioshin e a invasao: o disfarce cai no meio, e o fim diz o nome do comeco
		_tronos[Jandirus.Core.Ranks.RitualDoKaioshin.Cargo] = plateia.Conta;
		ReconciliarDadiva(plateia);
		// O CONVITE ACABA COM O NOME COM QUE COMECOU: oferecido a quem esta disfarcado, e respondido por ele ja sem o disfarce, as vezes de longe
		void SemConvites() { foreach (ServerPlayer p in Pessoas) p.NomesDeConvite.Clear(); }   // o nome de um convite de antes esconderia a oferta que nao anota
		void Resposta(string qual, ServerPlayer quem, Action oferecer, Action responder, bool deLonge = false)
		{
			Vestir(Disfarcado);
			SemConvites();
			CravarPosicao(eu, quem.Pos + new Vec2(ZoneCollision.TileSize, 0));
			CravarOlhar(quem, Facing.East);
			quem.AlvoId = eu.Id;
			AdiantoDoRelogioDeTeste += 60_000;
			string porQue = string.Join(" / ", Ouvir(oferecer));
			eu.Disfarce = null;
			if (deLonge) CravarPosicao(eu, quem.Pos + new Vec2(12 * ZoneCollision.TileSize, 0));
			leram = Ouvir(responder);
			Regra($"a resposta {qual} chega com o nome da oferta", leram.Any(x => x.Contains(Mascara484)) && !leram.Any(x => x.Contains(DeVerdade484)),
				$"{Tudo()} | {porQue}");
		}
		(plateia.Ficha.RitualDoKaioshinEm, eu.Ficha.ritualDoKaioshinRecebido) = (0, false);
		Resposta("do ritual", plateia, () => OferecerORitual(plateia), () => ResponderAoRitual(eu, aceitou: false));
		Resposta("do ritual aceito de longe", plateia, () => OferecerORitual(plateia), () => ResponderAoRitual(eu, aceitou: true), deLonge: true);
		Resposta("do aprendizado", plateia, () => VerboNomearAprendiz(plateia, eu.Id.ToString()), () => VerboResponderAprendizado(eu, aceitou: false));

		Vestir(Disfarcado);
		(plateia.Ficha.RitualDoKaioshinEm, eu.Ficha.ritualDoKaioshinRecebido) = (0, false);
		CravarPosicao(plateia, eu.Pos);
		bool comecou = ComecarORitual(plateia, eu);
		eu.Disfarce = null;
		leram = Leem(() => { Derrubar(eu, visita); TickDosRituais(); });
		Regra("o ritual que quebra diz com que nome ele entrou", comecou && leram.Any(x => x.Contains($"foi interrompido: {Mascara484} caiu.")),
			$"comecou {comecou}; {Algumas(leram, "ritual")}");
		foreach (bool ateOFim in new[] { false, true })
		{
			Vestir(Disfarcado);
			(plateia.Ficha.RitualDoKaioshinEm, eu.Ficha.ritualDoKaioshinRecebido) = (0, false);
			CravarPosicao(plateia, eu.Pos);
			comecou = ComecarORitual(plateia, eu);
			eu.Disfarce = null;
			RitualSemDomDeTeste = true;
			leram = Leem(() =>
			{
				if (!ateOFim) UsarVerboDoRitual(eu, RitualDoKaioshin.Verbo);
				else if (RitualDe(eu) is { } r) TerminarORitual(r);
			});
			RitualSemDomDeTeste = false;
			Regra(ateOFim ? "...e o que chega ao fim" : "...e o que ele mesmo interrompe", comecou && SoVisto(ateOFim
				? $"termina o {RitualDoKaioshin.Nome} em {Mascara484}." : $"foi interrompido: {Mascara484} interrompeu o ritual."), $"comecou {comecou}; {Tudo()}");
		}
		_tronos.Remove(Jandirus.Core.Ranks.RitualDoKaioshin.Cargo);
		ReconciliarDadiva(plateia);
		Vestir(Disfarcado);
		if (ChaveDePlaneta.Da(casa) is { } daInvasao && CorpoDaZona(casa) is { } mundo)
		{
			ComecarInvasao(eu, daInvasao, mundo, povo: false, dono: null);
			eu.Disfarce = null;
			leram = Leem(() => { if (_invasoes.TryGetValue(daInvasao, out Invasao? inv)) FracassarInvasao(inv, "a bancada"); });
			_proximaCampanha.Remove(eu.Assinatura);
			Vestir(Disfarcado);
			ComecarInvasao(eu, daInvasao, mundo, povo: false, dono: null);
			eu.Disfarce = null;
			List<string> venceu = Leem(() => { if (_invasoes.TryGetValue(daInvasao, out Invasao? inv)) VencerInvasao(inv); });
			_proximaCampanha.Remove(eu.Assinatura);
			_dominios.RemoveAll(d => d.Assinatura == eu.Assinatura);
			SalvarConquista();
			Regra("a invasao que vence diz com que nome ele invadiu",
				venceu.Any(x => x.Contains($"{Mascara484} é o novo soberano")) && !venceu.Any(x => x.Contains(DeVerdade484)), Algumas(venceu, "soberano"));
		}
		else leram = [];
		Regra("a invasao que fracassa diz com que nome ele invadiu", leram.Any(x => x.Contains($"por {Mascara484} FRACASSOU")), Algumas(leram, "FRACASSOU"));

		// ...e o planeta: a carga do Planet Destroy e o jornal
		using (new PalcoDeMortes(this))
		{
			Vestir(Tomado);
			(eu.Ficha.isVillain, eu.Ficha.Ki, eu.Ficha.expressedBP) = (true, 1e9, 1e15);
			recusa = string.Join(" / ", Ouvir(() => PlanetDestroy(eu)));
			bool carregando = _cargaDoPlanetDestroy.ContainsKey(eu.Id);
			leram = Leem(() => { eu.Combate.Nocautear(30); Andar(45); });
			Regra("nocautear o corpo TOMADO para o Planet Destroy", carregando && eu.CorpoDaPosse == null && !_cargaDoPlanetDestroy.ContainsKey(eu.Id),
				$"carregava {carregando}; ainda carrega {_cargaDoPlanetDestroy.ContainsKey(eu.Id)} | {recusa}");
			Regra("...e quem ouve le o nome do corpo", leram.Any(x => x.Contains($"A energia que {DoCorpo484} juntava sobre")), Algumas(leram, "juntava"));
			// ...e a que chega ao fim: o planeta leu um nome na carga, e o jornal diz o mesmo
			Vestir(Disfarcado);
			(eu.Ficha.isVillain, eu.Ficha.Ki, eu.Ficha.expressedBP) = (true, 1e9, 1e15);
			recusa = string.Join(" / ", Ouvir(() => PlanetDestroy(eu)));
			if (_cargaDoPlanetDestroy.TryGetValue(eu.Id, out var carga)) _cargaDoPlanetDestroy[eu.Id] = carga with { Item1 = 0.01 };
			eu.Disfarce = null;
			Andar(45);
			EstadoDaMorte? daCarga = ChaveDePlaneta.Da(casa) is { } daqui ? _mortos.De(daqui) : null;
			Regra("o jornal diz o nome com que a carga do Planet Destroy comecou", daCarga?.NomeDoAlgoz == Mascara484,
				$"{daCarga?.NomeDoAlgoz ?? "nao explodiu"} | {recusa}");
			AbortarMorte(casa, "a bancada do nome visto");
			Vestir(Disfarcado);
			ComecarMorteLenta(casa, 1e9, "a bancada do nome visto", eu.Id);
			eu.Disfarce = null;
			ComecarDestruicao(casa, 1e9, "a bancada do nome visto", eu.Id);   // o fim do pavio lento, minutos depois
			EstadoDaMorte? morte = ChaveDePlaneta.Da(casa) is { } chaveDaCasa ? _mortos.De(chaveDaCasa) : null;
			Regra("o jornal guarda com que nome ele destruiu o planeta", morte?.NomeDoAlgoz == Mascara484, morte?.NomeDoAlgoz ?? "sem registro");
			ZoneKey arlia = ZoneKey.Premade("Arlia");
			GarantirOJornal();
			_jornal.DoDia.Clear();
			ConsumarDestruicao(new EstadoDaMorte
			{
				Chave = ChaveDePlaneta.Da(arlia)?.Texto ?? "", Nome = arlia.Name, Fase = FaseDaMorte.Explodindo, Estagio = 3,
				BpDoAlgoz = 1e30, IdDoAlgoz = eu.Id, NomeDoAlgoz = Mascara484, Motivo = "a bancada do nome visto",
			}, arlia);
			leram = [.. _jornal.DoDia.Select(n => n.Texto)];
			Regra("a edicao do planeta destruido diz um nome so", SoVisto($"foi destruído por {Mascara484}.", $"{Mascara484} é PROCURADO"), Tudo());
			ZerarOsCrimes(FichaDe(eu));
			eu.Ficha.planetasDestruidos = 0;
		}
		FichaDe(plateia).Membro = true;
		Vestir(5);
		FichaDe(eu).Pontos = PatrulhaGalactica.PontosPorPlaneta;
		FichaDe(eu).Avistado.Add(ChaveDoAvistamento(eu.Zone));
		DarMissao(plateia, FichaDe(plateia));
		Regra("a missao da Patrulha nao manda atras de quem vai de carona", LocalizadoPelaPatrulha(eu) && NivelDeProcurado(eu) > 0
			&& FichaDe(plateia).Missao?.Alvo != eu.Assinatura, $"missao atras de {FichaDe(plateia).Missao?.NomeDoAlvo ?? "ninguem"}");
		FichaDe(plateia).Missao = null;
		ZerarOsCrimes(FichaDe(eu));
		FichaDe(eu).Avistado.Clear();
		Vestir(Tomado);
		FichaDe(outro).Pontos = PatrulhaGalactica.PontosPorPlaneta;
		leram = Ouvir(() => Denunciar(visita));
		Regra("o corpo tomado de um procurado se denuncia, mesmo que quem esta nele nao seja", leram.Count(x => x.Contains($"você denuncia {DoCorpo484} à Patrulha")) == 1
			&& SoVisto(), Tudo());
		ZerarOsCrimes(FichaDe(outro));
		Vestir(Disfarcado);
		FichaDe(eu).Pontos = PatrulhaGalactica.PontosPorPlaneta;
		Ouvir(() => Denunciar(visita));
		eu.Disfarce = null;
		leram = Leem(() => Prender(eu, null, 0, "a bancada", eu.NomeVisto));
		Regra("a recompensa da denuncia diz o nome denunciado", leram.Any(x => x.Contains($"pela denúncia de {Mascara484}"))
			&& !leram.Any(x => x.Contains($"pela denúncia de {DeVerdade484}")), Algumas(leram, "denúncia"));
		ZerarOsCrimes(FichaDe(eu));
		(FichaDe(eu).PresoAte, FichaDe(plateia).Missao) = (0, null);
		FichaDe(eu).Avistado.Clear();
		Vestir(Tomado);
		foreach (ServerPlayer p in new[] { eu, outro }) FichaDe(p).Pontos = PatrulhaGalactica.PontosPorPlaneta;
		leram = Ouvir(() => Denunciar(visita));
		Regra("a denuncia conta o corpo tomado uma vez so", leram.Count(x => x.Contains($"você denuncia {DoCorpo484} à Patrulha")) == 1 && SoVisto(), Tudo());
		DarMissao(plateia, FichaDe(plateia));
		string daMissao = FichaDe(plateia).Missao?.NomeDoAlvo ?? "sem missao";
		_patrulheiroDe[visita.Id] = eu.Id;
		leram = Leem(() => { Derrubar(eu, visita); Tick(); CumprirAsPrisoesPendentes(); });
		_patrulheiroDe.Remove(visita.Id);
		Regra("a prisao fala de quem caiu, e nao de quem estava dentro", eu.CorpoDaPosse == null && SoVisto($"prendeu {DoCorpo484} (", $"pela denúncia de {DoCorpo484}",
			$"{DoCorpo484} foi preso -- a sua missão"), $"missao atras de {daMissao}; {Tudo()}");
		(FichaDe(plateia).Membro, FichaDe(plateia).Missao) = (false, null);
		foreach (ServerPlayer p in new[] { eu, outro }) { ZerarOsCrimes(FichaDe(p)); FichaDe(p).PresoAte = 0; FichaDe(p).Avistado.Clear(); }

		// 7. os convites e as ofertas: o cartao e a janela dizem o nome visto, e o registro o de verdade
		void Oferta(string qual, Action<ServerPlayer> oferecer, string trecho)
		{
			Vestir(Disfarcado);
			(visita.PedidoDoMestre, visita.PedidoDeLicao, visita.PedidoDeFilho) = (null, null, null);
			AdiantoDoRelogioDeTeste += 60_000;
			string porQue = string.Join(" / ", Ouvir(() => oferecer(eu)));
			string cartao = Cartoes(visita);
			Regra($"o convite {qual} diz o nome visto", cartao.Contains($"{Mascara484}{trecho}") && !cartao.Contains(DeVerdade484), $"{cartao} | {porQue}");
		}
		_pedidosDeFusao.Clear();
		eu.Livro.Dar(PathDaDanca);
		visita.Livro.Dar(PathDaDanca);
		Oferta("da fusao", p =>
		{
			visita.Ficha.BP *= p.Ficha.expressedBP / Math.Max(visita.Ficha.expressedBP, 1);   // o convite mede os dois poderes, e o passeio inteiro os afasta
			RepercutirPoder(visita);
			Convidar(p, visita, TipoDeFusao.Danca);
		}, " quer se FUNDIR com você");
		_pedidosDeFusao.Clear();
		(propria.BP, visita.Ficha.BP) = (9_000_000, 1000);
		Oferta("do mestre", ConvidarAluno, " quer ser o seu MESTRE");
		eu.Livro.Dar(PathDaDanca);
		visita.Livro.Dar(PathDaDanca);
		void Iguais() { _pedidosDeFusao.Clear(); (propria.BP, visita.Ficha.BP) = (1000, 1000); RepercutirPoder(eu); RepercutirPoder(visita);
			visita.Ficha.BP *= eu.Ficha.expressedBP / Math.Max(visita.Ficha.expressedBP, 1); RepercutirPoder(visita); Convidar(visita, eu, TipoDeFusao.Danca); }
		Resposta("da fusao", visita, Iguais, () => ResponderAoConvite(eu, aceitou: false));
		Resposta("da fusao aceita de longe", visita, Iguais, () => ResponderAoConvite(eu, aceitou: true), deLonge: true);
		_pedidosDeFusao.Clear();
		(propria.BP, visita.Ficha.BP) = (1000, 9_000_000);
		Resposta("do mestre", visita, () => ConvidarAluno(visita), () => ResponderAoMestre(eu, aceitou: false));
		Resposta("do mestre aceita de longe", visita, () => ConvidarAluno(visita), () => ResponderAoMestre(eu, aceitou: true), deLonge: true);
		(string racaDela, visita.Ficha.Race) = (visita.Ficha.Race, "Yardrat");   // a lingua que se ensina e a da raca, e aqui todos se entendem
		(Dictionary<string, double> falava, propria.Linguas) = (propria.Linguas, []);
		Resposta("da lingua", visita, () => OferecerLingua(visita), () => ResponderALingua(eu, aceitou: false));
		(visita.Ficha.Race, propria.Linguas) = (racaDela, falava);
		Resposta("da juventude", visita, () => OferecerJuventudeG8(visita, "18"), () => ResponderJuventudeG8(eu, aceitou: false));
		int idadeDele = eu.Idade;
		Vestir(Disfarcado);
		SemConvites();
		visita.AlvoId = eu.Id;
		OferecerJuventudeG8(visita, "18");
		eu.Disfarce = null;
		leram = Ouvir(() => ResponderJuventudeG8(eu, aceitou: true));   // a frase vai pra zona inteira: quem ofereceu le o da oferta, e os outros o que veem
		Regra("a juventude aceita diz o nome da oferta a quem ofereceu, e o de agora aos outros",
			leram.Count(x => x.Contains($"os anos escorrem de {Mascara484}:")) == 1 && leram.Any(x => x.Contains($"os anos escorrem de {DeVerdade484}:")), Tudo());
		DarAIdade(eu, idadeDele);
		(propria.hiddenpotential, propria.liberarPotencialEm) = (100, 0);
		Resposta("do potencial", visita, () =>
		{
			(eu.Combate.Carencia, eu.Voando, visita.Voando, visita.AlvoId) = (0, false, false, eu.Id);   // a mira do verbo nao pega quem acabou de sair de uma cena
			OferecerPotencialG11(visita);
		}, () => ResponderPotencialG11(eu, aceitou: false));
		Vestir(0);
		CravarPosicao(eu, visita.Pos + new Vec2(ZoneCollision.TileSize, 0));
		(visita.AlvoId, visita.Disfarce) = (eu.Id, new DisfarceG12 { Nome = Copiado484, Raca = "Human", Genero = "Male", Visual = visita.Visual });
		SemConvites();
		OferecerJuventudeG8(visita, "18");
		visita.Disfarce = null;
		Regra("o cartao segue com o nome de quem ofereceu", Cartoes(eu).Contains(Copiado484) && !Cartoes(eu).Contains(Espiao484), Cartoes(eu));
		_ofertasDeJuventudeG8.Remove(eu.Conta);

		// o PRESENTE do dragao: o mundo leu o nome de verdade, e quem esta perto do corpo nao le frase nenhuma
		foreach (bool presente in new[] { false, true })
		{
			Vestir(Disfarcado);
			(eu.Ficha.hiddenpotential, eu.Ficha.liberarPotencialEm, _presenteado) = (100, 0, presente ? eu : null);
			leram = Leem(() => LiberarOPotencial(eu, eu, 1, autor: "Shenlong"));
			_presenteado = null;
			Regra(presente ? "...mas o PRESENTE dele so quem recebe le" : "o potencial que o dragao desperta diz o nome visto",
				leram.Any(x => x.Contains($"Shenlong desperta o potencial de {Mascara484}!")) != presente && SoVisto(), Tudo());
		}

		// ...e "Ajudar a transformar", no cartao do aluno, que diz o nome do registro
		Vestir(Disfarcado);
		visita.Forma.Liberar("ssj1");
		(propria.BP, visita.Ficha.BP, visita.RecargaDeEnsino, eu.PedidoDoMestre) = (50_000_000, 200_000_000, 0, null);
		Vincular(visita, eu);
		CravarPosicao(eu, visita.Pos + new Vec2(ZoneCollision.TileSize, 0));
		CravarOlhar(visita, Facing.East);
		SemConvites();
		leram = Ouvir(() => EnsinarPeloCartao(visita, eu.Assinatura));
		bool ofereceu = eu.PedidoDoMestre is { Despertar: true };
		Regra("ajudar a transformar, no cartao do aluno, diz o nome do cartao", ofereceu && leram.Any(x => x.Contains(DeVerdade484))
			&& !leram.Any(x => x.Contains(Mascara484)), Tudo());
		CravarPosicao(eu, visita.Pos + new Vec2(12 * ZoneCollision.TileSize, 0));
		leram = Ouvir(() => ResponderAoMestre(eu, aceitou: true));
		Regra("...ate o fim", leram.Any(x => x.Contains($"{DeVerdade484} se afastou.")) && !leram.Any(x => x.Contains(Mascara484)), Tudo());
		Desvincular(eu.Assinatura, "a bancada");
		(propria.BP, visita.Ficha.BP, visita.RecargaDeEnsino) = (9_000_000, 1000, 0);
		var sabia = visita.Livro;   // a visita sabe tudo neste palco: um livro novo, e a primeira que se deixa ensinar
		visita.Livro = new();
		Vestir(Disfarcado);
		visita.Livro.Conceder(200);          // a licao pede marcos a quem recebe
		string licao = _skills?.Todas.FirstOrDefault(s =>
			!s.Arvore && AvaliarLicao(eu, visita, s, naRecarga: false) == Jandirus.Core.Skills.RecusaDeLicao.Pode)?.Path ?? "";
		if (licao.Length == 0 && _skills != null)
			GD.Print("[nomevisto]      nenhuma licao serve: " + string.Join(' ', _skills.Todas.Where(s => !s.Arvore)
				.GroupBy(s => AvaliarLicao(eu, visita, s, naRecarga: false)).Select(g => $"{g.Key} {g.Count()}")));
		eu.RecargaDaLicao = 0;
		Oferta("da licao", p => OferecerLicao(p, licao, visita), " quer te ensinar");
		visita.Livro = sabia;
		propria.BP = 1000;
		Vestir(Tomado);
		Vincular(visita, eu);
		CravarPosicao(eu, chao + new Vec2(12 * ZoneCollision.TileSize, 0));
		visita.Customizadas.RemoveAll(x => x.Id == 1);
		visita.Customizadas.Add(new TecnicaCustomizada { Id = 1, Nome = "Raio da bancada", Criada = true });
		bool SoODoCartao(params string[] pedacos) => pedacos.All(y => leram.Any(x => x.Contains(y))) && !leram.Any(x => x.Contains(DoCorpo484));
		leram = Ouvir(() => LicaoPeloCartao(visita, $"{eu.Assinatura}|{licao}", tecnica: false));
		Regra("a licao pedida no cartao do aluno responde com o nome do cartao",
			leram.Any(x => x.StartsWith(DeVerdade484, StringComparison.Ordinal)) && SoODoCartao(), Tudo());
		leram = Ouvir(() => LicaoPeloCartao(visita, $"{eu.Assinatura}|1", tecnica: true));
		Regra("...e a tecnica dele", SoODoCartao($"{DeVerdade484} precisa estar colado em voce."), Tudo());
		CravarPosicao(eu, visita.Pos);
		(eu.PedidoDeLicao, visita.RecargaDaLicao) = (null, 0);
		eu.Customizadas.Clear();
		leram = Ouvir(() => { LicaoPeloCartao(visita, $"{eu.Assinatura}|1", tecnica: true); ResponderALicao(eu, aceitou: true); });
		Regra("...do gesto ao fim", SoODoCartao($"a mostrar Raio da bancada a {DeVerdade484}.", $"{DeVerdade484} aprendeu Raio da bancada."), Tudo());
		eu.Customizadas.Clear();
		visita.Customizadas.RemoveAll(x => x.Id == 1);
		Desvincular(eu.Assinatura, "a bancada");
		Vestir(Disfarcado);
		visita.RecargaDaLicao = 0;
		leram = Ouvir(() => OferecerLicao(visita, licao));
		Regra("...e a de quem esta na frente dele, com o nome que ele ve", SoVisto(Mascara484), Tudo());
		(eu.PedidoDeLicao, visita.RecargaDaLicao) = (null, 0);

		// ...as frases que mandam pra aba People, que guarda a pessoa
		void Conhecem() { visita.Social.Conhecidos.Remove(eu.Assinatura); leram = Ouvir(() => ConhecerMelhor(visita, eu, 60)); }
		Conhecem();
		Regra("a porta do amigo nao diz nome quando o da aba e outro", SoVisto("já conviveu com alguém o bastante") && !leram.Any(x => x.Contains(Mascara484)), Tudo());
		eu.Disfarce = null;
		Conhecem();
		Regra("...e diz quando e o mesmo", leram.Any(x => x.Contains($"já conviveu com {DeVerdade484} o bastante")), Tudo());
		visita.Social.Conhecidos.Remove(eu.Assinatura);
		Vestir(Disfarcado);
		CravarPosicao(visita, eu.Pos);
		leram = [PorQueNaoTemFilho(visita, eu)];
		Regra("...e a do filho", SoVisto("declarem AMOR um pelo outro na aba People") && !leram.Any(x => x.Contains(Mascara484)), Tudo());
		var bebe = new BebeACaminho { Pai = visita.Name, SigPai = visita.Assinatura, Mae = eu.Name, SigMae = eu.Assinatura };
		leram = Leem(() => NasceuDoBebe(plateia, bebe, aoLadoDaMae: true, default));
		Regra("o pai le um nome so da mae no parto",
			leram.Any(x => x.Contains($"o seu filho com {DeVerdade484}, nasceu!")) && !leram.Any(x => x.Contains(Mascara484)), Tudo());
		bebe = new BebeACaminho { DeOvo = true, Mae = eu.Name, SigMae = eu.Assinatura };
		leram = Leem(() => NasceuDoBebe(plateia, bebe, aoLadoDaMae: true, default));
		Regra("o ovo que choca diz o nome do registro",
			leram.Any(x => x.Contains($"acaba de sair do ovo de {DeVerdade484}!")) && !leram.Any(x => x.Contains(Mascara484)), Tudo());
		(string Dono, string Nome)[] supersAntes = [.. _supers.Select(x => (x.Dono, x.DonoNome))];
		Vestir(Disfarcado);
		foreach (SuperEsfera x in _supers) (x.Dono, x.DonoNome) = (eu.Assinatura, eu.Name);
		recusa = string.Join(" / ", Ouvir(() => TransferirAGuarda(eu, "#" + visita.Id)));
		OfertaDeGuarda? guarda = _ofertasDeGuarda.GetValueOrDefault(visita.Conta);
		Regra("a oferta das Super Esferas mostra o nome visto e registra o de verdade", guarda?.DeNomeVisto == Mascara484 && guarda.DeNome == DeVerdade484, recusa);
		leram = Leem(() => ResponderAGuarda(visita, aceitou: true));
		Regra("...e o anuncio tambem", leram.Any(x => x.Contains($"{Mascara484} confiou as")) && !leram.Any(x => x.Contains(DeVerdade484)) && _benefNome == DeVerdade484,
			$"{Algumas(leram, "confiou")} | no registro {_benefNome}");
		void DaVisita() { (_benefSig, _benefNome) = ("", ""); foreach (SuperEsfera x in _supers) (x.Dono, x.DonoNome) = (visita.Assinatura, visita.Name); }
		Resposta("da guarda", visita, () => { DaVisita(); TransferirAGuarda(visita, "#" + eu.Id); }, () => ResponderAGuarda(eu, aceitou: false));
		Resposta("da guarda aceita", visita, () => { DaVisita(); TransferirAGuarda(visita, "#" + eu.Id); }, () => ResponderAGuarda(eu, aceitou: true));
		Resposta("da doacao", visita, () => { DaVisita(); DoarSupers(visita, "#" + eu.Id); }, () => ResponderADoacao(eu, aceitou: true));
		// ...e o pedido registrado por procuracao: a visita escolhe, a plateia pronuncia, e quem ela escolheu esta disfarcado
		(_benefSig, _benefNome) = (visita.Assinatura, visita.Name);
		visita.Social.Conhecidos[eu.Assinatura] = new Conhecido { Assinatura = eu.Assinatura, Nome = eu.Name, Familiaridade = 3 };
		Vestir(Disfarcado);
		leram = Leem(() => RegistrarPedido(visita, $"inteligencia #{eu.Id}"));
		Regra("o presente registrado diz o nome da lista de conhecidos", leram.Any(x => x.Contains($"({DeVerdade484})")) && !leram.Any(x => x.Contains(Mascara484)),
			Algumas(leram, "registr"));
		(double dele, double dela, double dormiam) = (eu.Ficha.techmod, visita.Ficha.techmod, _supersDormemAte);
		foreach (SuperEsfera x in _supers) (x.Dono, x.DonoNome) = (plateia.Assinatura, plateia.Name);
		(plateia.Ficha.godtongue, _supersDormemAte, SuperShenronDeQualquerLugarDeTeste) = (true, 0, true);
		leram = Leem(() => ChamarOSuperShenron(plateia, ""));
		(_supersDormemAte, SuperShenronDeQualquerLugarDeTeste) = (dormiam, false);
		Regra("...e vai pra quem foi escolhido, e nao pra quem pediu", eu.Ficha.techmod > dele && visita.Ficha.techmod == dela,
			$"escolhido {dele:0.##} -> {eu.Ficha.techmod:0.##}; quem pediu {dela:0.##} -> {visita.Ficha.techmod:0.##}; {string.Join(" / ", leram.Take(3))}");
		Regra("...e os anuncios nao juntam o nome dele com o do disfarce", leram.Any(x => x.Contains($"para {DeVerdade484}!"))
			&& leram.Any(x => x.Contains($"{DeVerdade484} pede INTELIG")) && !leram.Any(x => x.Contains(Mascara484)), Algumas(leram, "ped"));
		(eu.Ficha.techmod, visita.Ficha.techmod) = (dele, dela);
		(_benefSig, _benefNome) = (visita.Assinatura, visita.Name);
		leram = Leem(() => RegistrarPedido(visita, $"sdb_reviver #{eu.Id}"));
		Regra("quem se escolhe pelo que se ve fica registrado com esse nome", leram.Any(x => x.Contains($"({Mascara484})")) && !leram.Any(x => x.Contains(DeVerdade484)),
			Algumas(leram, "registr"));
		(plateia.Disfarce, eu.Disfarce) = (eu.Disfarce, null);
		Regra("...e continua sendo ele, com o disfarce em outro",
			AlvoDoPedidoNaTela == Mascara484 && AcharNaLista([plateia, eu], AlvoDoRegistro) == eu, AlvoDoPedidoNaTela);
		plateia.Disfarce = null;
		_benefSig = _benefNome = _pedidoDoBenef = _alvoDoPedido = "";
		for (int i = 0; i < supersAntes.Length; i++) (_supers[i].Dono, _supers[i].DonoNome) = supersAntes[i];
		Vestir(Disfarcado);
		var linha = new EntradaDoDragao();
		PorPessoas(linha, visita, "bancada", [eu]);
		string escolha = string.Join(" / ", linha.Escolhas.Select(x => $"{x.Rotulo}, {x.Nota} [{x.Pedido}]"));
		Regra("a janela do desejo mostra o nome e a raca que se veem, e nao manda o de verdade nem escondido",
			escolha.StartsWith($"{Mascara484}, {NomeDaRaca.Bonito(outro.Race)}", StringComparison.Ordinal) && !escolha.Contains(DeVerdade484), escolha);

		// 8. o torneio, a missao da Patrulha, a amostra de sangue
		TorneioVivo? Inscrito()   // ele se inscreve disfarcado num torneio novo
		{
			if (_torneio != null) EncerrarTorneio(_torneio);
			Vestir(Disfarcado);
			ZoneKey terra = ZoneKey.Premade(_torneioCfg.Terra.Zona);
			MoveToZone(eu.Id, terra, PontoDeNascimento(terra));
			ComecarTorneio(TipoDeTorneio.Terra, "a bancada do nome visto");
			EscutaDoTorneio = leram = [];
			Ouvir(() => Verbo(eu, "trn_participar", ""));
			return _torneio;
		}
		if (Inscrito() is not null)
		{
			eu.Disfarce = null;
			SairDoTorneio(eu);
			Regra("quem desiste do torneio desiste com o nome da inscricao", SoVisto($"{Mascara484} se inscreveu!", $"{Mascara484} desistiu da inscricao."), Tudo());
		}
		if (Inscrito() is { } doWo)
		{
			FecharInscricoes(doWo);
			Regra("a chave do torneio leva o nome visto", doWo.Chave.NomeDe(eu.Assinatura) == Mascara484, doWo.Chave.NomeDe(eu.Assinatura));
			eu.Disfarce = null;
			SairDoTorneio(eu);
			Regra("...e quem sai dele sai com o da chave", SoVisto($"{Mascara484} saiu do torneio: a vez dele e W.O."), Tudo());
		}
		else Regra("a chave do torneio leva o nome visto", false, "sem torneio");
		if (Inscrito() is { } dosDois)   // os dois lados de uma fusao, inscritos antes dela: ela se desfaz a caminho da cadeira
		{
			eu.Disfarce = null;
			MoveToZone(outro.Id, eu.Zone, eu.Pos);
			Ouvir(() => Verbo(outro, "trn_participar", ""));
			Fundir(outro, eu, TipoDeFusao.Danca, estragada: false);
			string deAmbos = eu.NomeVisto;
			FecharInscricoes(dosDois);
			Regra("os dois lados de uma fusao entram na chave cada um com o seu nome", FusaoDe(eu.Id) == null
				&& deAmbos != DeVerdade484 && dosDois.Chave.NomeDe(eu.Assinatura) == DeVerdade484 && dosDois.Chave.NomeDe(outro.Assinatura) == DoCorpo484,
				$"fundidos {deAmbos}; na chave {dosDois.Chave.NomeDe(eu.Assinatura)} e {dosDois.Chave.NomeDe(outro.Assinatura)}");
		}
		if (Inscrito() is { } daArena)
		{
			FecharInscricoes(daArena);
			while (daArena.Chave.LutaAtual is { } l && l.A != eu.Assinatura && l.B != eu.Assinatura) daArena.Chave.Registrar(l.A, "bancada");
			if (daArena.Chave.LutaAtual is { } dele1)
			{
				(daArena.ChaveA, daArena.ChaveB, daArena.Fase) = (dele1.A, dele1.B, FaseDoTorneio.Luta);
				if (CorpoDaChave(dele1.A == eu.Assinatura ? dele1.B : dele1.A) is { } rival) CravarPosicao(rival, daArena.Arena.Centro);
				(eu.Voando, eu.Disfarce) = (false, null);
				leram.Clear();
				Juiz(daArena, 0.05);
			}
			Regra("o ring-out diz o nome da chave nas duas frases", SoVisto($"{Mascara484} pisou fora da arena! RING-OUT!", $"contra {Mascara484} (ring-out)!"), Tudo());
			bool mundo412 = GarantirMundo412();
			GarantirOJornal();
			_jornal.DoDia.Clear();
			leram.Clear();
			daArena.Chave.Campeao = eu.Assinatura;
			Premiar(daArena);
			leram.AddRange(_jornal.DoDia.Select(n => n.Texto));
			Regra("...e o campeao tem um nome so, no anuncio e no jornal", mundo412 && SoVisto($"e... {Mascara484}!!!", $"Campeão da liga · {Mascara484} · "), Tudo());
			if (_torneio != null) EncerrarTorneio(_torneio);
		}
		EscutaDoTorneio = null;

		// ...e o do Cell: o x1 que comecou com ele disfarcado
		string gritada = Mascara484.ToUpperInvariant();
		foreach (int caso in new[] { 0, 1, 2 })
		{
			Vestir(Disfarcado);
			ServerPlayer? cell = NascerNpc("cell_jr", casa, chao + new Vec2(4 * ZoneCollision.TileSize, 0), 484_010UL + (ulong)caso);
			if (cell == null) { Regra("o Cell da bancada nasceu", false); break; }
			var x1 = new TorneioDoCellVivo { Zona = casa, Desafiante = eu.Id, NomeDoDesafiante = eu.NomeVisto, Cell = cell.Id };
			(eu.Disfarce, eu.Voando, EscutaDoTorneioDoCell) = (null, false, []);
			if (caso == 0) JuizDoTorneioDoCell(x1, cell, 0.05);
			else if (caso == 1) CellMortoNaLuta(x1, cell, eu);
			else
			{
				_kamehamehaDoCell = new KamehamehaDoCellVivo { Cell = cell.Id };
				(LadoDeKi ladoDele, LadoDeKi ladoDoCell) = (new() { Quem = eu, Nome = Mascara484 }, new() { Quem = cell, Nome = cell.Name });
				Resolver(new DisputaDeKi { A = ladoDele, B = ladoDoCell, Zona = casa.Hash }, ladoDele, ladoDoCell, "a bancada");
			}
			leram = EscutaDoTorneioDoCell;
			EscutaDoTorneioDoCell = null;
			_kamehamehaDoCell = null;
			_cellSemVolta.Remove(cell.Id);
			Regra(caso == 0 ? "o ring-out no torneio do Cell diz o nome do desafio" : caso == 1 ? "...e quem o mata na luta tambem" : "...e quem vence o raio dele",
				SoVisto(caso == 0 ? $"{Mascara484} pisou fora da arena" : caso == 1 ? $"{gritada} DERROTOU" : $"O ataque de {gritada} ENGOLIU"), Tudo());
			if (_players.ContainsKey(cell.Id)) RemoverNpc(cell);
		}

		// ...e o corpo que se ve: o hospede que caiu disfarcado, e a lista de Saiyajins
		Vestir(0);
		outro.Disfarce = new DisfarceG12 { Nome = Copiado484, Raca = "Human", Genero = "Male", Visual = visita.Visual };
		corpos[Tomado].Entrar();
		leram = Leem(() => Falar(outro, Protocol.Fala.Diz, "frase do hospede", digitada: true));
		Regra("o hospede fala com o nome do corpo em que esta", outro.PossuidoPor != 0 && leram.Any(x => x.Contains(DoCorpo484) && x.Contains("frase do hospede"))
			&& !leram.Any(x => x.Contains(Copiado484)), $"{outro.NomeVisto}; {Tudo()}");
		Sozinho();
		Regra("...e o disfarce volta quando o Tuffle sai", outro.NomeVisto == Copiado484, outro.NomeVisto);
		outro.Disfarce = null;
		Vestir(Disfarcado);
		bool entreSaiyajins = SaiyajinsDeMolde(visita).Contains(eu);
		eu.Disfarce = null;
		Regra("quem imita outra raca sai da lista de Saiyajins", !entreSaiyajins && SaiyajinsDeMolde(visita).Contains(eu), $"disfarcado {entreSaiyajins}");
		Vestir(Disfarcado);

		// a missao: o procurado disfarcado, pelo caminho de producao -- e o nome dela e o do comeco, mesmo com ele ja sem o disfarce
		FichaDaPatrulha daVisita = FichaDe(visita), doProcurado = FichaDe(eu);
		(bool membro, double pontos) = (daVisita.Membro, doProcurado.Pontos);
		(daVisita.Membro, doProcurado.Pontos) = (true, PatrulhaGalactica.PontosPorPlaneta);
		doProcurado.Avistado.Add(ChaveDoAvistamento(eu.Zone));
		leram = Leem(() => DarMissao(visita, daVisita));
		Regra("a missao da Patrulha diz o nome visto", daVisita.Missao?.Alvo == eu.Assinatura && leram.Any(x => x.Contains($"{Mascara484} é procurado"))
			&& !leram.Any(x => x.Contains(DeVerdade484)), Algumas(leram, "MISS"));
		eu.Disfarce = null;
		string texto = daVisita.Missao is { } m0 ? TextoDaMissao(m0) : "sem missao";
		Regra("...e segue com o nome do comeco", texto.Contains($"{Mascara484} é procurado") && !texto.Contains(DeVerdade484), texto);
		(daVisita.Missao, daVisita.Membro, doProcurado.Pontos) = (null, membro, pontos);
		doProcurado.Avistado.Clear();
		Vestir(Disfarcado);
		Regra("a amostra de sangue leva o nome visto", AmostraDe(eu).Doador == Mascara484, AmostraDe(eu).Doador);

		// 9. quem veste o corpo de um Saiyajin veste o que se ve; e a fusao recusada nao conta a conta de ninguem
		Vestir(Tomado);
		string SemRoupa(Jandirus.Core.Appearance.Appearance a)
		{
			Jandirus.Core.Appearance.Appearance nu = a.Copiar();
			nu.Roupa.Clear();
			return System.Text.Json.JsonSerializer.Serialize(nu, comCampos);
		}
		VestirCorpoSaiyajin(copiado, eu);
		string vestiu = SemRoupa(copiado.Visual), doCorpo = SemRoupa(VisualDoCorpo(eu)), deDentro = SemRoupa(eu.Visual);
		Regra("o desejo do corpo Saiyajin copia o corpo que se ve", vestiu == doCorpo && doCorpo != deDentro && copiado.Genero == GeneroDoCorpo(eu),
			(vestiu == doCorpo ? "o do corpo" : vestiu == deDentro ? "o de quem esta dentro" : "outro") + (doCorpo == deDentro ? "; os dois sao IGUAIS" : ""));
		Sozinho();
		string nomeDaFicha = eu.Name;
		eu.Name = "Outronomecp";
		AccountSave? recusado = PodeApagarOPersonagem(eu, out string porque);
		eu.Name = nomeDaFicha;
		Regra("a recusa da fusao Namekuseijin nao diz conta nem personagem", recusado == null && porque.Length > 0 && !porque.Contains(Contas484[0])
			&& !porque.Contains(DeVerdade484) && !porque.Contains("Outronomecp"), porque);

		// 10. a criatura do Bio-Android Lab leva o nome do criador que o anuncio disse. Por ultimo: o corpo de palco vira outro.
		copiado.Disfarce = new DisfarceG12 { Nome = Mascara484, Raca = outro.Race, Genero = outro.Genero, Visual = outro.Visual };
		Obra tanque = ObraDeBancadaV21("Android_Creation_Mainframe", copiado.Pos + new Vec2(6 * ZoneCollision.TileSize, 0), copiado);
		tanque.Lab = 2;
		var fornada = new Gestacao { DonoConta = copiado.Conta, MaiorBp = 40_000, PrometidaEm = NowMs(),
			Amostras = { new Amostra { Raca = "Human", Doador = "Doador da Bancada", Bp = 40_000 } } };
		tanque.Fornada = fornada;
		NascerBioAndroide(copiado, tanque, fornada);
		Regra("a criatura do laboratorio leva o nome que se via do criador", copiado.Name == $"Bio-Androide de {Mascara484}", copiado.Name);
		if (_noChao.Remove(tanque)) GravarMundo();

		(c[2].Espia, c[3].Espia) = (null, null);
		surdo = true;
		Sozinho();
		Juntos();
	}
}
