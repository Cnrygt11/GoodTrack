using Microsoft.Extensions.Logging;
using Moq;
using GoodTrack.API.Abstractions.Services;
using GoodTrack.API.Infrastructure;
using GoodTrack.API.Infrastructure.Repositories;
using GoodTrack.API.Services.Etsy;

namespace GoodTrack.API.Tests;

/// <summary>Etsy testlerinin gerçek depolarla kullandığı okuyucu ve aktarıcı.</summary>
internal static class EtsyReceiptServices
{
    public static EtsyReceiptReader Reader(AppDbContext context, IEtsyApiClient apiClient)
        => new(apiClient, new PostgresSkippedEtsyOrderRepository(context), Mock.Of<ILogger<EtsyReceiptReader>>());

    public static EtsyReceiptImporter Importer(AppDbContext context, IProductService productService)
        => new(
            new PostgresCatalogRepository(context),
            new PostgresProductRepository(context),
            new PostgresUserRepository(context),
            productService,
            new PostgresSkippedEtsyOrderRepository(context),
            Mock.Of<ILogger<EtsyReceiptImporter>>());
}
