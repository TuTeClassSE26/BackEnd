pipeline {
    agent any

    options {
        skipDefaultCheckout(true)

        // Không chạy 2 pipeline cùng lúc
        disableConcurrentBuilds()

        // Tránh job treo
        timeout(time: 20, unit: 'MINUTES')

        timestamps()

        buildDiscarder(
            logRotator(numToKeepStr: '20')
        )
    }

    environment {
        APP_NAME = 'tuteclass-backend'

        // Image theo build number
        BUILD_IMAGE = "${APP_NAME}:${BUILD_NUMBER}"

        // Image docker-compose đang sử dụng
        DEPLOY_IMAGE = "${APP_NAME}:develop"

        // Giảm log rác của .NET
        DOTNET_CLI_TELEMETRY_OPTOUT = '1'
        DOTNET_NOLOGO = '1'
    }

    stages {

        // =====================================
        // SOURCE
        // =====================================

        stage('Checkout') {
            steps {
                script {
                    def scmVars = checkout scm

                    env.CURRENT_BRANCH = (
                        scmVars.GIT_BRANCH ?: ''
                    ).replaceFirst('^origin/', '')

                    env.GIT_COMMIT_SHORT = sh(
                        script: 'git rev-parse --short HEAD',
                        returnStdout: true
                    ).trim()
                }

                sh '''
                    echo "Branch: ${CURRENT_BRANCH}"
                    echo "Commit: ${GIT_COMMIT_SHORT}"
                '''
            }
        }


        // =====================================
        // CI
        // =====================================

        stage('Restore') {
            steps {
                sh '''
                    set -e

                    dotnet restore TuteClass.sln
                '''
            }
        }


        stage('Build') {
            steps {
                sh '''
                    set -e

                    dotnet build \
                        TuteClass.sln \
                        --configuration Release \
                        --no-restore
                '''
            }
        }


        stage('Test') {
            steps {
                sh '''
                    set -e

                    dotnet test \
                        TuteClass.sln \
                        --configuration Release \
                        --no-build \
                        --verbosity normal
                '''
            }
        }


        // =====================================
        // CD
        // Chỉ chạy khi branch = develop
        // =====================================

        stage('Build Docker Image') {

            when {
                expression {
                    env.CURRENT_BRANCH == 'develop'
                }
            }

            steps {
                sh '''
                    set -e

                    echo "Building Docker image..."

                    docker build \
                        --target final \
                        -t ${BUILD_IMAGE} \
                        .
                '''
            }
        }


        stage('Validate Compose') {

            when {
                expression {
                    env.CURRENT_BRANCH == 'develop'
                }
            }

            steps {
                sh '''
                    set -e

                    docker compose config -q
                '''
            }
        }


        stage('Deploy') {

            when {
                expression {
                    env.CURRENT_BRANCH == 'develop'
                }
            }

            steps {
                sh '''
                    set -e

                    echo "Saving current image for rollback..."

                    docker image inspect ${DEPLOY_IMAGE} \
                        --format '{{.Id}}' \
                        > .previous_image_id 2>/dev/null || true


                    echo "Promoting build ${BUILD_NUMBER}..."

                    docker tag \
                        ${BUILD_IMAGE} \
                        ${DEPLOY_IMAGE}


                    echo "Deploying application..."

                    docker compose up \
                        -d \
                        --no-build \
                        --force-recreate \
                        api
                '''
            }
        }


        stage('Health Check') {

            when {
                expression {
                    env.CURRENT_BRANCH == 'develop'
                }
            }

            steps {
                sh '''
                    echo "Checking API health..."

                    for i in 1 2 3 4 5 6 7 8 9 10
                    do
                        if curl \
                            --fail \
                            --silent \
                            http://localhost:8080/api/health/ping \
                            > /dev/null
                        then
                            echo "API is healthy."
                            exit 0
                        fi

                        echo "Attempt ${i}/10 - API not ready."
                        sleep 5
                    done


                    echo "Health check failed."


                    # ==========================
                    # ROLLBACK
                    # ==========================

                    if [ -s .previous_image_id ]
                    then
                        PREVIOUS_IMAGE=$(cat .previous_image_id)

                        echo "Rolling back to ${PREVIOUS_IMAGE}..."

                        docker tag \
                            ${PREVIOUS_IMAGE} \
                            ${DEPLOY_IMAGE}

                        docker compose up \
                            -d \
                            --no-build \
                            --force-recreate \
                            api

                        echo "Rollback completed."
                    else
                        echo "No previous image available."
                    fi

                    exit 1
                '''
            }
        }
    }


    // =========================================
    // POST BUILD
    // =========================================

    post {

        success {
            echo "Pipeline completed successfully."
        }

        failure {
            echo "Pipeline failed."

            sh '''
                if [ "${CURRENT_BRANCH:-}" = "develop" ] && \
                   command -v docker > /dev/null 2>&1
                then
                    docker compose logs \
                        --tail=100 \
                        api || true
                fi
            '''
        }

        always {
            sh '''
                if [ "${CURRENT_BRANCH:-}" = "develop" ] && \
                   command -v docker > /dev/null 2>&1
                then
                    docker image rm \
                        ${BUILD_IMAGE} \
                        2>/dev/null || true
                fi
            '''
        }
    }
}