using System.Text.Json;
using Godot;
using Jandirus.Core.Tech;
using Jandirus.Core.World;
using CorteDaSaga = Jandirus.Core.Stats.CorteDaSaga;

namespace Jandirus.Server;

/// <summary>
/// BANCADA `--custosalemteste` (2026-11-01) -- o pedido 213 do dono: *"E faca custo de reviver, custo de visitar mundo dos vivos morto etc
/// ser uma config de adm do server, assim n precisando recompilar o jogo sempre q for alterar algo"*. Roda no BOOT, com um admin e um
/// morto forjados, pelas portas de producao (o verb da aba Admin, a mesa do Enma, o arquivo do servidor):
///   C1 os PADROES: sem nada mudado, os custos sao as constantes de sempre;
///   C2 a VOLTA: o admin muda o preco (`admin_custos_alem revive 350.000`) e o Enma cobra exatamente ele; quem levou Hakai paga o
///      multiplicador novo;
///   C3 o PASSE: o preco novo sai da ficha, e o prazo e o dos dias novos;
///   C4 o ARQUIVO: o `servidor.json` guarda os quatro, o boot os le de volta (de volta ao padrao, o carregar os traz), e trocar o modo das
///      racas nao os apaga;
///   C5 o valor fora dos limites e RECUSADO com o motivo, e nada muda;
///   C6 o botao da mesa do Enma escreve os numeros novos;
///   C7 (2026-12-06, o pedido 299) o arquivo de ANTES do padrao de um dia: os 7 dias sem a marca viram 1; outro numero, e os 7 com a marca, ficam;
///   C7b a troca vai PRO DISCO, uma vez: o boot regrava esse arquivo com o 1 e a marca, e nao regrava o que nao guarda o padrao velho;
///   C8 o que o servidor grava leva a marca;
///   C9 o passe padrao, comprado de verdade, vale um dia do jogo, e o Enma fala no singular;
///   C10 as frases de um dia tem ingles (o tradutor do jogo, com o dicionario do disco).
///   C11 (2026-12-06, o pedido 300) o verb dos GANHOS ATE A DERROTA DO VEGETA muda a porcentagem (virgula ou ponto), grava o arquivo, o boot a
///       le de volta, o admin le a mudanca e o cartao da aba recebe o numero; C11b perguntar responde o numero e se o corte vale agora;
///   C12 o numero sobrevive as outras portas do arquivo (o modo das racas e os custos regravam o arquivo inteiro);
///   C13 o arquivo sem o campo le o padrao, 1%; C14 o numero fora de 0,01..100 no arquivo tambem;
///   C15 o verb recusa o numero fora de 0,01..100 dizendo o intervalo, e nada muda; C16 quem grava antes de o boot ler o numero le o do
///       arquivo primeiro; C17 as frases novas (do verb, do /sagagain e do cartao) tem ingles.
///
///     Godot --headless --path . --server --port 12821 --custosalemteste
/// </summary>
public sealed partial class GameServer
{
	private int _custoOk, _custoFalhou;
	private const int IdBaseDosCustosDoAlemDeTeste = 95_000;

	private void AfirmarCusto(string oque, bool passou, string detalhe = "")
	{
		if (passou) { _custoOk++; GD.Print($"[custosalem]   OK    {oque}   [{detalhe}]"); return; }
		_custoFalhou++;
		GD.PrintErr($"[custosalem]   FALHA {oque}   {detalhe}");
	}

	public void RodarBancadaDosCustosDoAlem()
	{
		_custoOk = _custoFalhou = 0;
		GD.Print("[custosalem] ================ OS CUSTOS DO OUTRO MUNDO SAO DO SERVIDOR (dono, 2026-11-01) ================");

		string caminho = Path.Combine(_store?.Pasta ?? PastaDosSaves(), NomeDoArquivoDoServidor);
		string? arquivoAntes = File.Exists(caminho) ? File.ReadAllText(caminho) : null;
		List<(int Quem, string Verbo, List<string> Itens)>? escolhasDeAntes = EscutaDeEscolhas;   // (o pedido 300) a escuta do cartao, devolvida no fim
		ZoneKey terra = ZoneKey.Premade("Earth");
		var corpos = new List<ServerPlayer>();
		ServerPlayer Forjar(int i, string nome)
		{
			var p = new ServerPlayer
			{
				Id = IdBaseDosCustosDoAlemDeTeste + i, Peer = null, Name = nome, Race = "Human", Genero = "Male", Idade = 25, Zone = terra,
				Pos = new Vec2(i * 3 * ZoneCollision.TileSize, 0), Conta = $"bancada_custosalem_{i}", Slot = 0,
				Ficha = new Jandirus.Core.Stats.Fighter { Race = "Human", BP = 10_000 }, Livro = new Jandirus.Core.Skills.SkillBook(),
			};
			p.Ficha.Class = "Normal";
			PorNoMundo(p);
			corpos.Add(p);
			return p;
		}

		try
		{
			// ---- C1) os padroes
			// (2026-12-06, o pedido 299) O PASSE PADRAO E DE UM DIA DO JOGO -- o dono: *"mude q a config padrao do tempo q vc pode visitar um
			// planeta como morto seja 1 dia (24 mins)"*. Eram 7. O 1 e os 24 min vao escritos a mao, pra a regua nao acompanhar a constante.
			CustosDoAlem.Padrao();
			AfirmarCusto("C1. os PADROES sao as constantes (200 mil a volta, Hakai 2x, 100 mil o passe) -- e o passe vale UM DIA DO JOGO, 24 min de "
					  + "relogio (eram 7 dias ate 2026-12-06, o pedido 299)",
					  CustosDoAlem.PrecoDoRevive == Alem.PrecoDoReviveDoEnma && CustosDoAlem.PrecoDoPasse == Alem.PrecoDoPasseDoEnma
					  && CustosDoAlem.DiasDoPasse == Alem.DiasDoPasseDoEnma && CustosDoAlem.DiasDoPasse == 1
					  && CustosDoAlem.MsDoPasse == 24 * 60 * 1000 && Alem.MsDoPasseDoEnma == 24 * 60 * 1000
					  && CustosDoAlem.MultiplicadorDoHakai == Jandirus.Core.Ranks.KitDoDeus.HakaiPrecoDoRevive, CustosDoAlem.Resumo());

			// ---- C1b) um dia se escreve no singular
			Interacoes.Acao[] mesaPadrao = Interacoes.De(Alem.TipoDoEnma);
			string passePadrao = mesaPadrao.FirstOrDefault(a => a.Verbo == "enma_passe").Rotulo ?? "";
			AfirmarCusto("C1b. UM DIA SE ESCREVE NO SINGULAR: o botao padrao da mesa do Enma diz \"1 dia\", e o resumo dos custos tambem",
					  passePadrao == "Visitar os vivos (100.000 zeni, 1 dia)" && CustosDoAlem.PrazoDoPasse == "1 dia"
					  && CustosDoAlem.Resumo().EndsWith("zeni por 1 dia", StringComparison.Ordinal), $"'{passePadrao}' / {CustosDoAlem.Resumo()}");

			// ---- C2) a volta paga
			ServerPlayer adm = Forjar(1, "bancada: o admin");
			ServerPlayer morto = Forjar(2, "bancada: o morto");
			List<string> mudou = Ouvir(() =>
			{
				AdminCustosDoAlem(adm, "revive 350.000");
				AdminCustosDoAlem(adm, "hakai 3");
			});
			bool aoLado = PalcoV30_MortoAoLadoDoEnma(morto.Id, 1_000_000);
			EnmaReviverPorZeni(morto);
			double pagou = 1_000_000 - morto.Ficha.Zeni;
			ServerPlayer apagado = Forjar(3, "bancada: o apagado por Hakai");
			apagado.Ficha.hakai_mark = true;
			double precoDoApagado = PrecoDoEnmaPara(apagado);
			AfirmarCusto("C2. a VOLTA: o admin muda o preco pelo verb da aba Admin e o Enma cobra EXATAMENTE ele; quem levou Hakai paga o multiplicador novo",
					  aoLado && !morto.Ficha.dead && Math.Abs(pagou - 350_000) < 0.5 && Math.Abs(precoDoApagado - 1_050_000) < 0.5
					  && mudou.Any(s => s.Contains("350.000")),
					  $"ao lado {aoLado}; vivo {!morto.Ficha.dead}; pagou {pagou:N0}; o apagado {precoDoApagado:N0}; {string.Join(" | ", mudou)}");

			// ---- C3) o passe
			AdminCustosDoAlem(adm, "passe 50000");
			AdminCustosDoAlem(adm, "dias 3");
			ServerPlayer visitante = Forjar(4, "bancada: quem visita");
			PalcoV30_MortoAoLadoDoEnma(visitante.Id, 1_000_000);
			long antes = NowMs();
			EnmaPasse(visitante, "Earth");
			double pagouOPasse = 1_000_000 - visitante.Ficha.Zeni;
			long prazo = visitante.Ficha.passe_do_enma_ate - antes;
			long tresDias = (long)(3 * Espaco.SegundosPorDiaInGame * 1000);
			AfirmarCusto("C3. o PASSE: o preco novo sai da ficha, e o prazo e o dos DIAS novos",
					  Math.Abs(pagouOPasse - 50_000) < 0.5 && Math.Abs(prazo - tresDias) < 5_000,
					  $"pagou {pagouOPasse:N0}; prazo {prazo / 1000.0:0} s (3 dias = {tresDias / 1000.0:0} s)");

			// ---- C4) o arquivo
			string gravado = File.Exists(caminho) ? File.ReadAllText(caminho) : "";
			Jandirus.Core.Races.ModoDeRacas modo = ModoDeRacas;
			EscolherModoDeRacas(modo, "a bancada dos custos");   // o modo das racas grava o mesmo arquivo: ele nao pode apagar os custos
			CustosDoAlem.Padrao();
			CarregarConfiguracaoDoServidor();
			AfirmarCusto("C4. o ARQUIVO: o servidor.json guarda os quatro, o boot os le de volta, e gravar o modo das racas nao os apaga",
					  CustosDoAlem.PrecoDoRevive == 350_000 && CustosDoAlem.MultiplicadorDoHakai == 3 && CustosDoAlem.PrecoDoPasse == 50_000
					  && CustosDoAlem.DiasDoPasse == 3 && ModoDeRacas == modo,
					  $"depois do carregar: {CustosDoAlem.Resumo()}; o arquivo: {gravado.Replace('\n', ' ')}");

			// ---- C5) fora dos limites
			string antesDaRecusa = CustosDoAlem.Resumo();
			List<string> recusas = Ouvir(() =>
			{
				AdminCustosDoAlem(adm, "dias 0");
				AdminCustosDoAlem(adm, "revive -5");
				AdminCustosDoAlem(adm, "hakai 0,5");
				AdminCustosDoAlem(adm, "lua 10");
			});
			AfirmarCusto("C5. o valor fora dos limites e RECUSADO com o motivo, e nada muda",
					  CustosDoAlem.Resumo() == antesDaRecusa && recusas.Count(s => s.Contains("inválido") || s.Contains("não conheço")) == 4,
					  string.Join(" | ", recusas));

			// ---- C6) o botao da mesa
			Interacoes.Acao[] mesa = Interacoes.De(Alem.TipoDoEnma);
			string volta = mesa.FirstOrDefault(a => a.Verbo == "enma_reviver").Rotulo ?? "";
			string passe = mesa.FirstOrDefault(a => a.Verbo == "enma_passe").Rotulo ?? "";
			AfirmarCusto("C6. o BOTAO da mesa do Enma escreve os numeros novos",
					  volta == "Voltar à vida (350.000 zeni)" && passe == "Visitar os vivos (50.000 zeni, 3 dias)", $"'{volta}' / '{passe}'");

			// ---- C7) (2026-12-06, o pedido 299) o arquivo de antes do padrao de um dia
			// O `servidor.json` vai inteiro a cada gravacao: o de antes desta data guarda "7" sem ninguem ter escolhido. Os arquivos daqui sao
			// escritos a mao, como estao nos servidores: sem a marca do padrao novo (o de antes) e com ela (o de agora).
			string modoDeAgora = TextoDoModo(ModoDeRacas);
			int DiasLidosDe(string campos)
			{
				File.WriteAllText(caminho, "{\"ModoDeRacas\":\"" + modoDeAgora + "\"," + campos + "}");
				CustosDoAlem.Padrao();
				CarregarConfiguracaoDoServidor();
				return CustosDoAlem.DiasDoPasse;
			}
			int seteDeAntes = DiasLidosDe("\"DiasDoPasseDoEnma\":7");
			int tresDeAntes = DiasLidosDe("\"DiasDoPasseDoEnma\":3");
			int seteDeAgora = DiasLidosDe("\"DiasDoPasseDoEnma\":7,\"PasseComOPadraoDeUmDia\":true");
			int semOCampo = DiasLidosDe("\"PrecoDoPasseDoEnma\":50000");
			AfirmarCusto("C7. O ARQUIVO DE ANTES DO PEDIDO 299 (sem a marca do padrao novo): os 7 dias que ele guarda eram o padrao velho e VIRAM 1; outro "
					  + "numero fica como esta; e os 7 gravados DEPOIS (com a marca) sao escolha do admin e ficam",
					  seteDeAntes == 1 && tresDeAntes == 3 && seteDeAgora == 7 && semOCampo == 1,
					  $"7 sem a marca -> {seteDeAntes}; 3 sem a marca -> {tresDeAntes}; 7 com a marca -> {seteDeAgora}; sem o campo -> {semOCampo}");

			// ---- C7b) (2026-12-06, a revisao do pedido 299) a troca do padrao velho vai PRO DISCO, uma vez
			// So na memoria, o arquivo guardaria "7" sem a marca pra sempre, e o 7 que o admin escrevesse nele a mao (com o servidor desligado)
			// seria trocado a cada boot. O boot que faz a troca regrava o arquivo; o que nao guarda o padrao velho fica com os mesmos bytes.
			string deAntes = "{\"ModoDeRacas\":\"" + modoDeAgora + "\",\"PrecoDoPasseDoEnma\":50000,\"DiasDoPasseDoEnma\":7}";
			File.WriteAllText(caminho, deAntes);
			CustosDoAlem.Padrao();
			CarregarConfiguracaoDoServidor();
			string regravado = File.ReadAllText(caminho);
			string aMao = regravado.Replace("\"DiasDoPasseDoEnma\": 1", "\"DiasDoPasseDoEnma\": 7", StringComparison.Ordinal);
			File.WriteAllText(caminho, aMao);
			CustosDoAlem.Padrao();
			CarregarConfiguracaoDoServidor();
			int seteAMao = CustosDoAlem.DiasDoPasse;
			string depoisDoSeteAMao = File.ReadAllText(caminho);
			string deTresDias = deAntes.Replace("\"DiasDoPasseDoEnma\":7", "\"DiasDoPasseDoEnma\":3", StringComparison.Ordinal);
			File.WriteAllText(caminho, deTresDias);
			CustosDoAlem.Padrao();
			CarregarConfiguracaoDoServidor();
			string depoisDosTresDias = File.ReadAllText(caminho);
			AfirmarCusto("C7b. A TROCA DO PADRAO VELHO VAI PRO DISCO, UMA VEZ: o boot que le os 7 dias sem a marca regrava o arquivo com 1 dia e a marca "
					  + "(o preco do passe e o modo das racas ficam); o 7 que o admin escreve a mao nesse arquivo e lido como 7; e o boot nao regrava o "
					  + "arquivo que nao guarda o padrao velho (os mesmos bytes)",
					  regravado.Contains("\"DiasDoPasseDoEnma\": 1", StringComparison.Ordinal)
					  && regravado.Contains("\"PasseComOPadraoDeUmDia\": true", StringComparison.Ordinal)
					  && regravado.Contains("\"PrecoDoPasseDoEnma\": 50000", StringComparison.Ordinal)
					  && regravado.Contains("\"ModoDeRacas\": \"" + modoDeAgora + "\"", StringComparison.Ordinal)
					  && aMao != regravado && seteAMao == 7 && depoisDoSeteAMao == aMao && depoisDosTresDias == deTresDias,
					  $"7 a mao -> {seteAMao}; o de 3 dias depois do boot: {depoisDosTresDias.Replace('\n', ' ')}; "
					  + $"o regravado: {regravado.Replace('\n', ' ')}");

			// ---- C8) o que o servidor grava daqui pra frente leva a marca
			AdminCustosDoAlem(adm, "dias 7");
			string comAMarca = File.Exists(caminho) ? File.ReadAllText(caminho) : "";
			CustosDoAlem.Padrao();
			CarregarConfiguracaoDoServidor();
			AfirmarCusto("C8. ...E O QUE O SERVIDOR GRAVA LEVA A MARCA: o admin escolhe 7 dias pela aba Admin, o arquivo guarda os 7 com a marca do padrao "
					  + "novo, e o boot le 7",
					  comAMarca.Contains("\"PasseComOPadraoDeUmDia\": true", StringComparison.Ordinal)
					  && comAMarca.Contains("\"DiasDoPasseDoEnma\": 7", StringComparison.Ordinal) && CustosDoAlem.DiasDoPasse == 7,
					  $"depois do carregar: {CustosDoAlem.Resumo()}; o arquivo: {comAMarca.Replace('\n', ' ')}");

			// ---- C9) o passe padrao, comprado de verdade: um dia, e o Enma fala no singular
			CustosDoAlem.Padrao();
			ServerPlayer deUmDia = Forjar(5, "bancada: o passe de um dia");
			bool aoLadoDeNovo = PalcoV30_MortoAoLadoDoEnma(deUmDia.Id, 1_000_000);
			List<string> oferta = Ouvir(() => EnmaOuvir(deUmDia));
			List<string> livro = Ouvir(() => EnmaPasse(deUmDia, ""));
			long antesDoCarimbo = NowMs();
			List<string> carimbo = Ouvir(() => EnmaPasse(deUmDia, "Earth"));
			long prazoDeUmDia = deUmDia.Ficha.passe_do_enma_ate - antesDoCarimbo;
			List<string> ditas = [.. oferta, .. livro, .. carimbo];
			AfirmarCusto("C9. O PASSE PADRAO, COMPRADO DE VERDADE, VALE UM DIA DO JOGO (24 min de relogio) -- e o Enma fala no singular: a oferta da mesa, o "
					  + "livro dos mundos, o carimbo e a descida dizem \"1 dia\", e ninguem diz \"1 dias\"",
					  aoLadoDeNovo && Math.Abs(prazoDeUmDia - 24 * 60 * 1000) < 5_000
					  && oferta.Any(s => s.Contains("zeni, 1 dia entre os vivos")) && livro.Any(s => s.Contains("zeni, 1 dia entre os vivos"))
					  && carimbo.Any(s => s.Contains("\"1 dia entre os vivos")) && carimbo.Any(s => s.Contains("O passe vence em 1 dia do jogo."))
					  && !ditas.Any(s => s.Contains("1 dias")),
					  $"prazo {prazoDeUmDia / 1000.0:0} s; {string.Join(" | ", ditas)}");

			// ---- C10) (2026-12-06, a revisao do pedido 299) as frases de UM dia tem ingles
			// As sete linhas do singular entraram no `lingua-en.json` com o pedido 299: sem elas, a de "dias" nao casa com "1 dia" e o jogador de
			// lingua inglesa le a frase meio a meio. E o tradutor do jogo, com o dicionario do disco, nas frases OUVIDAS em C9, nos dois botoes
			// da mesa (o padrao, que tem linha propria, e o de outro preco, que sai pelo molde) e no resumo que o admin le.
			var ingles = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
			List<string> resumoDito = Ouvir(() => AdminCustosDoAlem(adm, ""));
			AdminCustosDoAlem(adm, "passe 50000");
			string botaoDeOutroPreco = Interacoes.De(Alem.TipoDoEnma).FirstOrDefault(a => a.Verbo == "enma_passe").Rotulo ?? "";
			CustosDoAlem.Padrao();
			string[] emIngles = [.. ditas.Select(s => ingles.Traduzir(s)), ingles.Traduzir(passePadrao), ingles.Traduzir(botaoDeOutroPreco),
								 .. resumoDito.Select(s => ingles.Traduzir(s))];
			string[] frasesDeUmDia =
			[
				"\"Or, for 100.000 zeni, 1 day among the living -- dead, halo and all, and back here at the end.",
				"opens the book of worlds: \"For 100.000 zeni, 1 day among the living -- still dead, halo and all.",
				"stamps a pass on your record: \"1 day among the living -- not one more.",
				"halo on your head. The pass expires in 1 in-game day.",
				"Visit the living (100,000 zeni, 1 day)",
				"Visit the living (50.000 zeni, 1 day)",
				"pass 100.000 zeni for 1 day.",
			];
			string[] semIngles = [.. frasesDeUmDia.Where(e => !emIngles.Any(s => s.Contains(e, StringComparison.Ordinal)))];
			AfirmarCusto("C10. AS FRASES DE UM DIA TEM INGLES (o tradutor do jogo, com o dicionario do disco): a oferta, o livro, o carimbo, a descida, "
					  + "os dois botoes da mesa (o padrao e o de outro preco) e o resumo dos custos saem inteiros, com \"1 day\"",
					  semIngles.Length == 0 && !emIngles.Any(s => s.Contains("1 dia", StringComparison.Ordinal)),
					  (semIngles.Length == 0 ? "" : "FALTOU: " + string.Join(" | ", semIngles) + " -- ") + string.Join(" | ", emIngles));

			// ---- C11) (2026-12-06, o pedido 300) a porcentagem dos ganhos ate a derrota do Vegeta, pelo verb da aba Admin
			// O dono: *"adicione a opcao do adm pode mudar tb o valor do corte (vai ter como ele escolher a % dos ganhos ate derrota de vegeta, o
			// padrao sendo 1%)"*. O numero mora no mesmo `servidor.json` dos custos (ver `GameServer.GanhoDaSaga.cs`); a virgula decimal vale. O
			// cartao da aba recebe "porcento|corte" pelas escolhas (a escuta delas e a da `--v030teste`).
			var escolhasDoGanho = new List<(int Quem, string Verbo, List<string> Itens)>();
			EscutaDeEscolhas = escolhasDoGanho;
			string ItemDoCartao() =>
				escolhasDoGanho.LastOrDefault(e => e.Quem == adm.Id && e.Verbo == VerboDoGanhoDaSaga).Itens?.FirstOrDefault() ?? "(nada)";
			CorteDaSaga.Mudar(CorteDaSaga.PorcentoPadrao);
			List<string> mudouOGanho = Ouvir(() => AdminGanhoDaSaga(adm, "2,5"));
			double peloVerbo = CorteDaSaga.Porcento;
			string comOGanho = File.Exists(caminho) ? File.ReadAllText(caminho) : "";
			string itemDaMudanca = ItemDoCartao();
			CorteDaSaga.Mudar(CorteDaSaga.PorcentoPadrao);
			CarregarConfiguracaoDoServidor();
			string corteAgora = CorteDaSaga.Ligado ? "1" : "0";
			AfirmarCusto("C11. **O VERB MUDA OS GANHOS ATE A DERROTA DO VEGETA, GRAVA, E O BOOT LE DE VOLTA**: `admin_ganho_da_saga 2,5` (com virgula) poe 2,5%, o "
					  + "servidor.json guarda 2.5, o carregar traz o numero de volta, o admin le a mudanca e o cartao da aba recebe \"2.5|corte\"",
					  peloVerbo == 2.5 && comOGanho.Contains("\"PorcentoDosGanhosAteOVegeta\": 2.5", StringComparison.Ordinal) && CorteDaSaga.Porcento == 2.5
					  && mudouOGanho.Contains("[admin] bancada: o admin mudou os ganhos de poder até a derrota do Vegeta na Terra para 2,5%.")
					  && itemDaMudanca == "2.5|" + corteAgora,
					  $"pelo verb {peloVerbo}; depois do carregar {CorteDaSaga.Porcento}; cartao '{itemDaMudanca}'; {string.Join(" | ", mudouOGanho)}; "
					  + $"o arquivo: {comOGanho.Replace('\n', ' ')}");

			// ---- C11b) perguntar: o numero e se o corte vale agora (o servidor antes da derrota do Vegeta), no chat e pro cartao
			escolhasDoGanho.Clear();
			List<string> respostaDoGanho = Ouvir(() => AdminGanhoDaSaga(adm, ""));
			string respostaEsperada = "[admin] ganhos de poder até a derrota do Vegeta na Terra: 2,5% -- " + (CorteDaSaga.Ligado
				? "o corte está valendo agora (o Vegeta ainda não foi derrotado)." : "o corte não está valendo agora: os ganhos estão inteiros.");
			string itemDaPergunta = ItemDoCartao();
			AfirmarCusto("C11b. PERGUNTAR (o verb sem numero) RESPONDE O NUMERO E SE O CORTE VALE AGORA: a linha no chat, \"2.5|corte\" pro cartao, e nada muda",
					  respostaDoGanho.Count == 1 && respostaDoGanho[0] == respostaEsperada && itemDaPergunta == "2.5|" + corteAgora && CorteDaSaga.Porcento == 2.5,
					  $"corte valendo {CorteDaSaga.Ligado}; cartao '{itemDaPergunta}'; {string.Join(" | ", respostaDoGanho)}");

			// ---- C12) o numero sobrevive as outras portas do arquivo
			EscolherModoDeRacas(ModoDeRacas, "a bancada dos ganhos ate o Vegeta");
			AdminCustosDoAlem(adm, "dias 2");
			string depoisDasOutras = File.Exists(caminho) ? File.ReadAllText(caminho) : "";
			CorteDaSaga.Mudar(CorteDaSaga.PorcentoPadrao);
			CarregarConfiguracaoDoServidor();
			AfirmarCusto("C12. **O NUMERO SOBREVIVE AS OUTRAS PORTAS DO ARQUIVO**: gravar o modo das racas e mudar um custo do Outro Mundo regravam o servidor.json "
					  + "INTEIRO, e os 2,5% continuam nele (e o custo novo tambem)",
					  depoisDasOutras.Contains("\"PorcentoDosGanhosAteOVegeta\": 2.5", StringComparison.Ordinal) && CorteDaSaga.Porcento == 2.5
					  && CustosDoAlem.DiasDoPasse == 2,
					  $"depois do carregar: {CorteDaSaga.Porcento}% e {CustosDoAlem.Resumo()}; o arquivo: {depoisDasOutras.Replace('\n', ' ')}");

			// ---- C13/C14) o arquivo escrito a mao: sem o campo, com um numero, fora do intervalo. Antes de cada leitura a memoria tem 2,5: o
			// que se le tem de ser o do arquivo (ou o padrao), e nao o de antes.
			double PorcentoLidoDe(string campo)
			{
				File.WriteAllText(caminho, "{\"ModoDeRacas\":\"" + modoDeAgora + "\"" + campo + "}");
				CorteDaSaga.Mudar(2.5);
				CarregarConfiguracaoDoServidor();
				return CorteDaSaga.Porcento;
			}
			double semOCampoDoGanho = PorcentoLidoDe("");
			double comCinco = PorcentoLidoDe(",\"PorcentoDosGanhosAteOVegeta\":5");
			double comOMinimo = PorcentoLidoDe(",\"PorcentoDosGanhosAteOVegeta\":0.01");
			AfirmarCusto("C13. O ARQUIVO SEM O CAMPO (o de antes do pedido 300) LE O PADRAO DO DONO, 1% -- e nao o numero de antes (2,5); com o campo, o numero dele",
					  semOCampoDoGanho == 1 && comCinco == 5 && comOMinimo == 0.01,
					  $"sem o campo -> {semOCampoDoGanho}; 5 -> {comCinco}; 0.01 -> {comOMinimo}");
			double comZero = PorcentoLidoDe(",\"PorcentoDosGanhosAteOVegeta\":0");
			double comDemais = PorcentoLidoDe(",\"PorcentoDosGanhosAteOVegeta\":250");
			double comNegativo = PorcentoLidoDe(",\"PorcentoDosGanhosAteOVegeta\":-3");
			AfirmarCusto("C14. O NUMERO FORA DE 0,01 A 100 NO ARQUIVO (editado a mao) VIRA O PADRAO, 1% -- e nao fica o de antes (2,5)",
					  comZero == 1 && comDemais == 1 && comNegativo == 1, $"0 -> {comZero}; 250 -> {comDemais}; -3 -> {comNegativo}");

			// ---- C15) o verb recusa o numero fora do intervalo
			AdminGanhoDaSaga(adm, "2,5");
			string antesDaRecusaDoGanho = File.Exists(caminho) ? File.ReadAllText(caminho) : "";
			List<string> recusasDoGanho = Ouvir(() =>
			{
				foreach (string ruim in new[] { "0", "100,5", "-1", "muito", "NaN", "0,001" }) AdminGanhoDaSaga(adm, ruim);
			});
			bool nadaMudou = CorteDaSaga.Porcento == 2.5 && (File.Exists(caminho) ? File.ReadAllText(caminho) : "") == antesDaRecusaDoGanho;
			AdminGanhoDaSaga(adm, "100");
			double noTeto = CorteDaSaga.Porcento;
			AdminGanhoDaSaga(adm, "0.01");
			double noPiso = CorteDaSaga.Porcento;
			AfirmarCusto("C15. **O NUMERO FORA DE 0,01 A 100 E RECUSADO PELO VERB**, dizendo o intervalo, e nada muda (nem o numero, nem o arquivo); "
					  + "os dois limites passam",
					  nadaMudou && recusasDoGanho.Count == 6 && noTeto == 100 && noPiso == 0.01
					  && recusasDoGanho.All(s => s.StartsWith("[admin] porcentagem inválida: '", StringComparison.Ordinal)
												 && s.EndsWith("' (de 0,01 a 100, como 1 ou 0,5)", StringComparison.Ordinal)),
					  $"nada mudou {nadaMudou}; teto {noTeto}; piso {noPiso}; {string.Join(" | ", recusasDoGanho)}");

			// ---- C16) quem grava antes de o boot ler o numero (a tela de hospedar escolhe o modo antes de o servidor subir) le o do arquivo primeiro
			File.WriteAllText(caminho, "{\"ModoDeRacas\":\"" + modoDeAgora + "\",\"PorcentoDosGanhosAteOVegeta\":7}");
			CorteDaSaga.Mudar(CorteDaSaga.PorcentoPadrao);
			_ganhoDaSagaLido = false;
			EscolherModoDeRacas(ModoDeRacas, "a bancada dos ganhos ate o Vegeta, antes do boot");
			string depoisDaTela = File.Exists(caminho) ? File.ReadAllText(caminho) : "";
			AfirmarCusto("C16. QUEM GRAVA O ARQUIVO ANTES DE O BOOT LER O NUMERO (a tela de hospedar) LE O DO ARQUIVO PRIMEIRO: os 7% gravados continuam no arquivo "
					  + "e na memoria, e o padrao nao e escrito por cima deles",
					  depoisDaTela.Contains("\"PorcentoDosGanhosAteOVegeta\": 7", StringComparison.Ordinal) && CorteDaSaga.Porcento == 7,
					  $"na memoria {CorteDaSaga.Porcento}; o arquivo: {depoisDaTela.Replace('\n', ' ')}");

			// ---- C17) as frases novas tem ingles (o tradutor do jogo, com o dicionario do disco, o mesmo da C10)
			// O que o verb DISSE (a resposta, a mudanca, a recusa) tem de ser uma das frases daqui; as do cartao da aba (o cliente) e a explicacao
			// do `/sagagain` vao escritas, como na `--comandosteste`. A resposta vai nas duas formas, com e sem o corte valendo.
			List<string> ditasDoGanho = [.. Ouvir(() => AdminGanhoDaSaga(adm, "2,5")), .. Ouvir(() => AdminGanhoDaSaga(adm, "")),
										 .. Ouvir(() => AdminGanhoDaSaga(adm, "muito"))];
			string explicacaoDoSagagain = Jandirus.Core.Verbos.ComandosDeAdmin.Achar("sagagain")?.Descricao ?? "(nao ha /sagagain na tabela)";
			(string Pt, string En)[] frasesDoGanho =
			[
				("[admin] ganhos de poder até a derrota do Vegeta na Terra: 2,5% -- o corte está valendo agora (o Vegeta ainda não foi derrotado).",
				 "[admin] power gains until Vegeta's defeat on Earth: 2,5% -- the cut applies right now (Vegeta hasn't been defeated yet)."),
				("[admin] ganhos de poder até a derrota do Vegeta na Terra: 2,5% -- o corte não está valendo agora: os ganhos estão inteiros.",
				 "[admin] power gains until Vegeta's defeat on Earth: 2,5% -- the cut doesn't apply right now: gains are full."),
				("[admin] bancada: o admin mudou os ganhos de poder até a derrota do Vegeta na Terra para 2,5%.",
				 "[admin] bancada: o admin changed the power gains until Vegeta's defeat on Earth to 2,5%."),
				("[admin] porcentagem inválida: 'muito' (de 0,01 a 100, como 1 ou 0,5)", "[admin] invalid percentage: 'muito' (from 0.01 to 100, like 1 or 0.5)"),
				(explicacaoDoSagagain, "Power gains until Vegeta's defeat on Earth, in % (from 0.01 to 100). With nothing, shows it."),
				("[porcento]", "[percent]"),
				("Ganhos até a derrota do Vegeta", "Gains until Vegeta's defeat"),
				("Ganhos de poder até a derrota do Vegeta na Terra, em % (de 0,01 a 100; o padrão é 1).",
				 "Power gains until Vegeta's defeat on Earth, in % (from 0.01 to 100; the default is 1)."),
				("Hoje: 2,5% -- o corte está valendo agora (o Vegeta ainda não foi derrotado).",
				 "Currently: 2,5% -- the cut applies right now (Vegeta hasn't been defeated yet)."),
				("Hoje: 2,5% -- o corte não está valendo agora: os ganhos estão inteiros.", "Currently: 2,5% -- the cut doesn't apply right now: gains are full."),
				("Porcentagem dos ganhos", "Percentage of gains"),
				("Salvar", "Save"),
				("Atualizar", "Refresh"),
				("pergunta ao servidor a porcentagem de agora", "asks the server for the current percentage"),
			];
			List<string> tortasDoGanho = [.. frasesDoGanho.Where(f => ingles.Traduzir(f.Pt) != f.En).Select(f => $"\"{f.Pt}\" -> \"{ingles.Traduzir(f.Pt)}\"")];
			List<string> ditasSemFrase = [.. ditasDoGanho.Where(s => !frasesDoGanho.Any(f => f.Pt == s))];
			AfirmarCusto("C17. AS FRASES DOS GANHOS ATE A DERROTA DO VEGETA TEM INGLES (o tradutor do jogo, com o dicionario do disco): a resposta (com e sem o "
					  + "corte valendo), a mudanca, a recusa, a explicacao e o argumento do /sagagain e os textos do cartao -- e o que o verb disse e uma delas",
					  ditasDoGanho.Count == 3 && ditasSemFrase.Count == 0 && tortasDoGanho.Count == 0,
					  $"ditas {ditasDoGanho.Count}; sem frase: {string.Join(" | ", ditasSemFrase)}; tortas: {string.Join(" | ", tortasDoGanho)}");

			// ---- C18 a C24) (2026-12-08, o pedido 323) o BP inicial de raca e classe, pelo verb da aba Admin e do /bpinicial
			// O dono: *"adicione uma opcao na aba de adm q desativa ou ativa bp inicial de racas e classes, assim ao desativar TODO MUNDO comeca
			// com 10 de bp n importa a classe ou raca"*. O bit mora no mesmo `servidor.json` (ver `GameServer.BpInicial.cs`); o cartao da aba
			// recebe "1"/"0" pelas escolhas (a escuta e a da C11).
			const string LigouPt = "[admin] bancada: o admin ligou o BP inicial de raça e classe: cada personagem novo nasce com o BP da raça e "
								   + "da classe dele.";
			const string DesligouPt = "[admin] bancada: o admin desligou o BP inicial de raça e classe: todo personagem novo nasce com 10 de BP, "
									  + "qualquer que seja a raça ou a classe.";
			const string RespostaLigadoPt = "[admin] BP inicial de raça e classe: ligado -- cada personagem novo nasce com o BP da raça e da classe dele.";
			const string RespostaDesligadoPt = "[admin] BP inicial de raça e classe: desligado -- todo personagem novo nasce com 10 de BP, qualquer "
											   + "que seja a raça ou a classe.";
			string ItemDoBp() =>
				escolhasDoGanho.LastOrDefault(e => e.Quem == adm.Id && e.Verbo == VerboDoBpInicial).Itens?.FirstOrDefault() ?? "(nada)";
			string ArquivoDoBp() => File.Exists(caminho) ? File.ReadAllText(caminho) : "";
			bool ArquivoDiz(bool ligado) => ArquivoDoBp().Contains($"\"BpInicialDeRacaEClasse\": {(ligado ? "true" : "false")}", StringComparison.Ordinal);

			// ---- C18) desligar (de ligado): o verb, o arquivo, o boot, o aviso e o cartao. Cada regua daqui poe o estado de partida dela.
			BpInicialDeRacaEClasse = true;
			escolhasDoGanho.Clear();
			List<string> desligouOBp = Ouvir(() => AdminBpInicial(adm, "0"));
			bool desligadoPeloVerbo = !BpInicialDeRacaEClasse, arquivoDesligado = ArquivoDiz(false);
			string itemDoDesligar = ItemDoBp();
			BpInicialDeRacaEClasse = true;
			CarregarConfiguracaoDoServidor();
			bool bootLeuDesligado = !BpInicialDeRacaEClasse;
			AfirmarCusto("C18. (o pedido 323) **O VERB DESLIGA O BP INICIAL DE RACA E CLASSE, GRAVA, E O BOOT LE DE VOLTA**: `admin_bp_inicial 0` "
					  + "desliga, o servidor.json guarda false, o carregar traz o desligado de volta, o admin le a mudanca e o cartao recebe \"0\"",
					  desligadoPeloVerbo && arquivoDesligado && bootLeuDesligado && desligouOBp.Contains(DesligouPt) && itemDoDesligar == "0",
					  $"pelo verb {desligadoPeloVerbo}; arquivo {arquivoDesligado}; boot {bootLeuDesligado}; cartao '{itemDoDesligar}'; "
					  + $"{string.Join(" | ", desligouOBp)}; o arquivo: {ArquivoDoBp().Replace('\n', ' ')}");

			// ---- C18b) ...e ligar (de desligado)
			BpInicialDeRacaEClasse = false;
			escolhasDoGanho.Clear();
			List<string> ligouOBp = Ouvir(() => AdminBpInicial(adm, "1"));
			bool ligadoPeloVerbo = BpInicialDeRacaEClasse, arquivoLigado = ArquivoDiz(true);
			string itemDoLigar = ItemDoBp();
			AfirmarCusto("C18b. (o pedido 323) ...E O \"1\" LIGA DE NOVO: o servidor.json guarda true, o admin le a mudanca e o cartao recebe \"1\"",
					  ligadoPeloVerbo && arquivoLigado && itemDoLigar == "1" && ligouOBp.Contains(LigouPt),
					  $"pelo verb {ligadoPeloVerbo}; arquivo {arquivoLigado}; cartao '{itemDoLigar}'; {string.Join(" | ", ligouOBp)}");

			// ---- C19) perguntar (ligado)
			BpInicialDeRacaEClasse = true;
			string arquivoAntesDaPergunta = ArquivoDoBp();
			escolhasDoGanho.Clear();
			List<string> respostaDoBp = Ouvir(() => AdminBpInicial(adm, ""));
			string itemDaPerguntaDoBp = ItemDoBp();
			AfirmarCusto("C19. (o pedido 323) PERGUNTAR (o verb sem nada) RESPONDE SE ESTA LIGADO: a linha no chat, \"1\" pro cartao, e nada muda "
					  + "(nem o bit, nem o arquivo)",
					  respostaDoBp.Count == 1 && respostaDoBp[0] == RespostaLigadoPt && itemDaPerguntaDoBp == "1" && BpInicialDeRacaEClasse
					  && ArquivoDoBp() == arquivoAntesDaPergunta,
					  $"cartao '{itemDaPerguntaDoBp}'; {string.Join(" | ", respostaDoBp)}");

			// ---- C20) o arquivo escrito a mao: sem o campo (o de antes do pedido) le ligado; com false, desligado
			File.WriteAllText(caminho, "{\"ModoDeRacas\":\"" + modoDeAgora + "\"}");
			BpInicialDeRacaEClasse = false;
			CarregarConfiguracaoDoServidor();
			bool semCampoLeLigado = BpInicialDeRacaEClasse;
			File.WriteAllText(caminho, "{\"ModoDeRacas\":\"" + modoDeAgora + "\",\"BpInicialDeRacaEClasse\":false}");
			CarregarConfiguracaoDoServidor();
			bool comFalseLeDesligado = !BpInicialDeRacaEClasse;
			AfirmarCusto("C20. (o pedido 323) O ARQUIVO SEM O CAMPO (o de antes do pedido) LE LIGADO -- e nao o desligado que estava na memoria; com o "
					  + "campo false, le desligado",
					  semCampoLeLigado && comFalseLeDesligado, $"sem o campo: ligado {semCampoLeLigado}; com false: desligado {comFalseLeDesligado}");

			// ---- C21) o valor que nao e 1 nem 0
			bool bitAntesDasRecusas = BpInicialDeRacaEClasse;
			string arquivoAntesDasRecusas = ArquivoDoBp();
			List<string> recusasDoBp = [];
			foreach (string ruim in new[] { "talvez", "2", "sim", "-1" }) recusasDoBp.AddRange(Ouvir(() => AdminBpInicial(adm, ruim)));
			bool nadaMudouNoBp = BpInicialDeRacaEClasse == bitAntesDasRecusas && ArquivoDoBp() == arquivoAntesDasRecusas;
			AfirmarCusto("C21. (o pedido 323) O VALOR QUE NAO E 1 NEM 0 E RECUSADO pelo verb, dizendo os dois, e nada muda (nem o bit, nem o arquivo)",
					  recusasDoBp.Count == 4 && nadaMudouNoBp
					  && recusasDoBp.All(r => r.StartsWith("[admin] valor inválido: '", StringComparison.Ordinal)
											  && r.EndsWith("' (1 liga, 0 desliga)", StringComparison.Ordinal)),
					  $"nada mudou {nadaMudouNoBp}; {string.Join(" | ", recusasDoBp)}");

			// ---- C22) as outras portas do arquivo (de desligado, no arquivo e na memoria), e a tela de hospedar (quem grava antes de o boot
			// ler o bit)
			File.WriteAllText(caminho, "{\"ModoDeRacas\":\"" + modoDeAgora + "\",\"BpInicialDeRacaEClasse\":false}");
			BpInicialDeRacaEClasse = false;
			EscolherModoDeRacas(ModoDeRacas, "a bancada do BP inicial");
			AdminCustosDoAlem(adm, "dias 2");
			AdminGanhoDaSaga(adm, "2,5");
			bool sobreviveuAsPortas = ArquivoDiz(false) && !BpInicialDeRacaEClasse;
			File.WriteAllText(caminho, "{\"ModoDeRacas\":\"" + modoDeAgora + "\",\"BpInicialDeRacaEClasse\":false}");
			BpInicialDeRacaEClasse = true;
			_bpInicialLido = false;
			EscolherModoDeRacas(ModoDeRacas, "a bancada do BP inicial, antes do boot");
			bool telaDeHospedar = ArquivoDiz(false) && !BpInicialDeRacaEClasse;
			AfirmarCusto("C22. (o pedido 323) O BIT SOBREVIVE AS OUTRAS PORTAS DO ARQUIVO (o modo das racas, um custo, os ganhos ate o Vegeta), e quem "
					  + "grava antes de o boot ler o bit (a tela de hospedar) le o do arquivo primeiro: o desligado fica no arquivo e na memoria",
					  sobreviveuAsPortas && telaDeHospedar,
					  $"as portas {sobreviveuAsPortas}; a tela de hospedar {telaDeHospedar}; o arquivo: {ArquivoDoBp().Replace('\n', ' ')}");

			// ---- C23) quem nasce, desligado e ligado: pela porta unica do personagem novo, como o CreateChar
			double BpDeQuemNasce(string raca, string classe, double pai = 0, double mae = 0) =>
				Nascer(new Jandirus.Core.Races.CharacterDraft { Name = "Bancada do BP", Race = raca, Age = 18 }, "Bancada do BP", classe, pai, mae).BP;
			BpInicialDeRacaEClasse = false;
			double[] nascidosDesligado = [BpDeQuemNasce("Saiyan", "Legendary"), BpDeQuemNasce("Frost Demon", "Mutant Frost Demon"),
										  BpDeQuemNasce("Human", "", 1_000_000, 1_000_000), BpDeQuemNasce("Human", "")];
			BpInicialDeRacaEClasse = true;
			double[] nascidosLigado = [BpDeQuemNasce("Saiyan", "Legendary"), BpDeQuemNasce("Frost Demon", "Mutant Frost Demon"),
									   BpDeQuemNasce("Human", "", 1_000_000, 1_000_000)];
			AfirmarCusto("C23. (o pedido 323) **DESLIGADO, TODO MUNDO NASCE COM 10**: o Saiyajin Lendario, o Frost Demon mutante, o filho de pais de "
					  + "1 milhao (a heranca fica de fora) e o humano comum -- todos com 10 de BP",
					  nascidosDesligado.All(bp => bp == BpDeQuemNasceSemSemente), string.Join(" | ", nascidosDesligado));
			AfirmarCusto("C23b. (o pedido 323) ...E LIGADO, A SEMENTE E A HERANCA VALEM -- o par da C23: o Lendario com 1.000 ou mais, o mutante com "
					  + "1 milhao ou mais, o filho dos pais de 1 milhao com mais de 10 mil",
					  nascidosLigado[0] >= 1_000 && nascidosLigado[1] >= 1_000_000 && nascidosLigado[2] > 10_000, string.Join(" | ", nascidosLigado));

			// ---- C24) as frases novas tem ingles (o tradutor do jogo, com o dicionario do disco, o mesmo da C10 e da C17)
			List<string> ditasDoBp = [.. Ouvir(() => AdminBpInicial(adm, "0")), .. Ouvir(() => AdminBpInicial(adm, "")),
									  .. Ouvir(() => AdminBpInicial(adm, "1")), .. Ouvir(() => AdminBpInicial(adm, "")),
									  .. Ouvir(() => AdminBpInicial(adm, "talvez"))];
			string explicacaoDoBpinicial = Jandirus.Core.Verbos.ComandosDeAdmin.Achar("bpinicial")?.Descricao ?? "(nao ha /bpinicial na tabela)";
			(string Pt, string En)[] frasesDoBp =
			[
				(RespostaLigadoPt, "[admin] starting BP by race and class: on -- each new character is born with the BP of their race and class."),
				(RespostaDesligadoPt, "[admin] starting BP by race and class: off -- every new character is born with 10 BP, whatever the race or "
									  + "class."),
				(LigouPt, "[admin] bancada: o admin turned on starting BP by race and class: each new character is born with the BP of their "
						  + "race and class."),
				(DesligouPt, "[admin] bancada: o admin turned off starting BP by race and class: every new character is born with 10 BP, "
							 + "whatever the race or class."),
				("[admin] valor inválido: 'talvez' (1 liga, 0 desliga)", "[admin] invalid value: 'talvez' (1 turns it on, 0 turns it off)"),
				(explicacaoDoBpinicial, "Starting BP by race and class: 1 turns it on, 0 turns it off (when off, every new character is born with "
										+ "10 BP). With nothing, shows it."),
				("[valor]", "[value]"),
				("BP inicial de raça e classe", "Starting BP by race and class"),
				("Desligado, todo personagem que nascer daqui pra frente começa com 10 de BP, qualquer que seja a raça ou a classe. Quem já "
				 + "existe não muda.", "When off, every character born from now on starts with 10 BP, whatever the race or class. Existing "
				 + "characters don't change."),
				("Hoje: ligado -- cada personagem novo nasce com o BP da raça e da classe dele.",
				 "Currently: on -- each new character is born with the BP of their race and class."),
				("Hoje: desligado -- todo personagem novo nasce com 10 de BP.", "Currently: off -- every new character is born with 10 BP."),
				("Ligar", "Turn on"),
				("Desligar", "Turn off"),
				("pergunta ao servidor se está ligado agora", "asks the server whether it is on right now"),
			];
			List<string> tortasDoBp = [.. frasesDoBp.Where(f => ingles.Traduzir(f.Pt) != f.En).Select(f => $"\"{f.Pt}\" -> \"{ingles.Traduzir(f.Pt)}\"")];
			List<string> ditasSemFraseDoBp = [.. ditasDoBp.Where(s => !frasesDoBp.Any(f => f.Pt == s))];
			AfirmarCusto("C24. (o pedido 323) AS FRASES DO BP INICIAL TEM INGLES (o tradutor do jogo, com o dicionario do disco): as duas respostas, as "
					  + "duas mudancas, a recusa, a explicacao e o argumento do /bpinicial e os textos do cartao -- e o que o verb disse e uma delas",
					  ditasDoBp.Count == 5 && ditasSemFraseDoBp.Count == 0 && tortasDoBp.Count == 0,
					  $"ditas {ditasDoBp.Count}; sem frase: {string.Join(" | ", ditasSemFraseDoBp)}; tortas: {string.Join(" | ", tortasDoBp)}");
		}
		finally
		{
			// O ARQUIVO VOLTA AO QUE ERA (ou some, se nao havia), e os custos e o modo com ele
			try
			{
				if (arquivoAntes != null) File.WriteAllText(caminho, arquivoAntes);
				else if (File.Exists(caminho)) File.Delete(caminho);
			}
			catch (Exception e) { GD.PushWarning($"[custosalem] nao devolvi o {NomeDoArquivoDoServidor}: {e.Message}"); }
			CustosDoAlem.Padrao();
			CorteDaSaga.Mudar(CorteDaSaga.PorcentoPadrao);   // (o pedido 300) ...e os ganhos ate a derrota do Vegeta: o que o arquivo devolvido disser
			EscutaDeEscolhas = escolhasDeAntes;
			CarregarConfiguracaoDoServidor();
			foreach (ServerPlayer p in corpos)
			{
				_players.Remove(p.Id);
				ZoneList(p.Zone.Hash).Remove(p);
			}
		}
		GD.Print($"[custosalem] ================ {_custoOk} passaram, {_custoFalhou} falharam ================");
	}
}
