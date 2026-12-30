FROM scratch AS minilm
ARG REVISION=1110a243fdf4706b3f48f1d95db1a4f5529b4d41
ADD --chmod=644 --checksum=sha256:6fd5d72fe4589f189f8ebc006442dbb529bb7ce38f8082112682524616046452 https://huggingface.co/sentence-transformers/all-MiniLM-L6-v2/resolve/${REVISION}/onnx/model.onnx /model/model.onnx
ADD --chmod=644 https://huggingface.co/sentence-transformers/all-MiniLM-L6-v2/resolve/${REVISION}/vocab.txt /model/vocab.txt

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/HireNow.Api -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
COPY --from=minilm /model /app/model
USER $APP_UID
ENTRYPOINT ["dotnet", "HireNow.Api.dll"]
